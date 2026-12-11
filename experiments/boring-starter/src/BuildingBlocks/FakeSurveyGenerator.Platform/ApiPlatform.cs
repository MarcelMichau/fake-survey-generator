using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Web;
using Scalar.AspNetCore;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Audit;
using FakeSurveyGenerator.Platform.Features;
using FakeSurveyGenerator.Platform.Idempotency;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.Platform.Persistence;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Platform;

public static class ApiPlatform
{
    public const string PerCallerRateLimitPolicy = "per-caller";

    public static readonly ApiVersion V1 = new(1);

    public static TBuilder AddApiPlatform<TBuilder>(this TBuilder builder, Action<AuthenticationBuilder>? configureAuthentication = null)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;

        services.AddOptions<ApiOptions>().BindConfiguration(ApiOptions.SectionName)
            .Validate(options => options.Docs.OAuth.Authority is not { } authority || authority is { IsAbsoluteUri: true, Scheme: "https" },
                "Api:Docs:OAuth:Authority must be an absolute https URL, for example https://contoso.ciamlogin.com/<tenant-id>.")
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ApiOptions>, ApiOptionsValidator>();
        services.AddHttpContextAccessor();
        services.AddCurrentActor();
        services.AddSingleton(TimeProvider.System);

        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.TraceId.ToHexString() ?? context.HttpContext.TraceIdentifier));

        AddAuthentication(builder, configureAuthentication);
        services.AddRequiredScopeOrAppPermissionAuthorization();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddApiVersioning(options =>
            {
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
                options.DefaultApiVersion = V1;
                options.ReportApiVersions = true;
            })
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            });

        services.AddEndpointsApiExplorer();
        services.AddOpenApiCore();
        services.AddSingleton<IAdditionalOpenApiDocumentNameResolver, ApiVersionDocumentNames>();
        services.ConfigureAll<OpenApiOptions>(ApiDocTransformers.Configure);

        builder.AddApiFeatureFlags();
        builder.AddApplicationCache();

        services.AddValidation();
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, AuditTrail.JsonTypeInfoResolver);
        });

        AddRateLimiting(services);
        services.AddRequestTimeouts();
        services.AddOptions<RequestTimeoutOptions>().Configure<IOptions<ApiOptions>>((timeouts, api) =>
            timeouts.DefaultPolicy = new RequestTimeoutPolicy
            {
                Timeout = api.Value.RequestTimeout,
                TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
            });

        builder.AddPlatformDatabase();
        services.AddScoped<IIdempotencyStore, SqlIdempotencyStore>();
        return builder;
    }

    public static RouteGroupBuilder MapApi(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        return endpoints.NewVersionedApi()
            .MapGroup("/v{version:apiVersion}")
            .HasApiVersion(V1)
            .RequireAuthorization()
            .RequireRateLimiting(PerCallerRateLimitPolicy);
    }

    public static IApplicationBuilder UseCallerTelemetry(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var logger = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("FakeSurveyGenerator.Caller");
        return app.Use(async (http, next) =>
        {
            if (TokenActor.From(http.User) is not { } caller)
            {
                await next(http);
                return;
            }

            var tags = CallerTags(caller);
            if (Activity.Current is { } activity)
            {
                foreach (var (key, value) in tags)
                {
                    activity.SetTag(key, value);
                }
            }

            using (logger.BeginScope(tags))
            {
                await next(http);
            }
        });
    }

    public static IEndpointRouteBuilder MapApiDocs(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        if (!endpoints.ServiceProvider.GetRequiredService<IOptions<ApiOptions>>().Value.Docs.Enabled)
        {
            return endpoints;
        }

#pragma warning disable AV0030
        endpoints.MapOpenApi().AllowAnonymous();
#pragma warning restore AV0030
        var signIn = EntraDocsSignIn.From(endpoints.ServiceProvider);
        endpoints.MapScalarApiReference((options, context) =>
        {
            foreach (var version in endpoints.DescribeApiVersions())
            {
                options.AddDocument(version.GroupName);
            }

            if (signIn is null)
            {
                options.AddPreferredSecuritySchemes(ApiDocTransformers.BearerScheme);
                return;
            }

            options.AddPreferredSecuritySchemes(ApiDocTransformers.OAuthScheme)
                .AddAuthorizationCodeFlow(ApiDocTransformers.OAuthScheme, flow =>
                {
                    flow.ClientId = signIn.ClientId;
                    flow.Pkce = Pkce.Sha256;
                    flow.RedirectUri = $"{context.Request.Scheme}://{context.Request.Host}/scalar/";
                });
        }).AllowAnonymous();

        return endpoints;
    }

    private static void AddAuthentication(IHostApplicationBuilder builder, Action<AuthenticationBuilder>? configure)
    {
        var authentication = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme);
        if (!string.IsNullOrWhiteSpace(builder.Configuration["AzureAd:ClientId"]))
        {
            authentication.AddMicrosoftIdentityWebApi(builder.Configuration, "AzureAd");
        }
        else
        {
            authentication.AddJwtBearer();
        }

        configure?.Invoke(authentication);
    }

    private static void AddRateLimiting(IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(PerCallerRateLimitPolicy, http =>
            {
                var limits = http.RequestServices.GetRequiredService<IOptions<ApiOptions>>().Value.RateLimiting;
                var caller = TokenActor.From(http.User)?.Id ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetTokenBucketLimiter(caller, _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = limits.TokenLimit,
                    TokensPerPeriod = limits.TokensPerPeriod,
                    ReplenishmentPeriod = limits.ReplenishmentPeriod,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
            });
            options.OnRejected = async (context, _) =>
            {
                var http = context.HttpContext;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = http,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests",
                        Detail = "The rate limit for this caller was exceeded. Retry after the Retry-After interval.",
                        Extensions = { ["code"] = "rate-limit.exceeded" },
                    },
                });
            };
        });
    }

    private static KeyValuePair<string, object?>[] CallerTags(Actor caller) =>
    [
        new("enduser.id", caller.Id),
        new("fakesurveygenerator.caller.type", caller.Type == ActorType.User ? "user" : "service"),
        new("fakesurveygenerator.caller.client_app_id", caller.ClientAppId),
    ];
}
