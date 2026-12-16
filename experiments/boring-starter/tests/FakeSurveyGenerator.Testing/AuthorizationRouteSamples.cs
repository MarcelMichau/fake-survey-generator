using Microsoft.AspNetCore.Routing;

namespace FakeSurveyGenerator.Testing;

internal static class AuthorizationRouteSamples
{
    public static IReadOnlyDictionary<string, string>? For(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName switch
        {
            _ => null,
        };
}
