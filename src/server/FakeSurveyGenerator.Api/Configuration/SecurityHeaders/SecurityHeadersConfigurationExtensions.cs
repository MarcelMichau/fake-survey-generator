namespace FakeSurveyGenerator.Api.Configuration.SecurityHeaders;

internal static class SecurityHeadersConfigurationExtensions
{
    public const string ApiDocsPolicy = "ApiDocs";

    extension(IHostApplicationBuilder builder)
    {
        public IHostApplicationBuilder AddSecurityHeadersConfiguration()
        {
            builder.Services.AddSecurityHeaderPolicies(policies => policies
                .SetDefaultPolicy(policy => policy.AddCrossOriginOpenerPolicy(x => x.SameOrigin()))
                .AddPolicy(ApiDocsPolicy, policy => policy.AddCrossOriginOpenerPolicy(x => x.UnsafeNone())));

            return builder;
        }
    }

    extension(WebApplication app)
    {
        public IApplicationBuilder UseSecurityHeadersConfiguration()
        {
            app.UseSecurityHeaders();

            return app;
        }
    }
}
