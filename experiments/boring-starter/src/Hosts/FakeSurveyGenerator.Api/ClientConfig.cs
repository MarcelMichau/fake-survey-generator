using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Api;

internal sealed class ClientIdentityOptions
{
    public const string SectionName = "Client:Identity";

    public string? ClientId { get; set; }

    [Url]
    public string? Authority { get; set; }

    public IList<string> Scopes { get; } = [];
}

[OptionsValidator]
internal sealed partial class ClientIdentityOptionsValidator : IValidateOptions<ClientIdentityOptions>;

internal static class ClientIdentityModes
{
    public const string DevToken = "devToken";

    public const string Msal = "msal";
}

internal sealed record MsalClientConfig(string ClientId, string Authority, IReadOnlyList<string> Scopes);

internal sealed record ClientConfigResponse(string IdentityMode, MsalClientConfig? Msal);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ClientConfigResponse))]
internal sealed partial class ClientConfigJsonContext : JsonSerializerContext;

internal static class ClientConfig
{
    public static WebApplicationBuilder AddClientConfig(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<ClientIdentityOptions>().BindConfiguration(ClientIdentityOptions.SectionName)
            .Validate(options => string.IsNullOrWhiteSpace(options.ClientId) == string.IsNullOrWhiteSpace(options.Authority),
                "Client:Identity needs both ClientId and Authority, or neither.")
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ClientIdentityOptions>, ClientIdentityOptionsValidator>();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, ClientConfigJsonContext.Default));
        return builder;
    }

    public const string Path = "/client-config.json";

    public static IEndpointRouteBuilder MapClientConfig(this IEndpointRouteBuilder endpoints)
    {
#pragma warning disable AV0030
        endpoints.MapGet(Path, (IOptions<ClientIdentityOptions> options) => TypedResults.Ok(For(options.Value)))
            .ExcludeFromDescription()
            .AllowAnonymous();
#pragma warning restore AV0030
        return endpoints;
    }

    internal static ClientConfigResponse For(ClientIdentityOptions options) =>
        string.IsNullOrWhiteSpace(options.ClientId) || string.IsNullOrWhiteSpace(options.Authority)
            ? new ClientConfigResponse(ClientIdentityModes.DevToken, null)
            : new ClientConfigResponse(ClientIdentityModes.Msal, new MsalClientConfig(options.ClientId, options.Authority, [.. options.Scopes]));
}
