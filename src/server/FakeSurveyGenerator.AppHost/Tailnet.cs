namespace FakeSurveyGenerator.AppHost;

internal static class Tailnet
{
    public const int RedisInsightPort = 5540;

    private static readonly HashSet<int> PublishedPorts = [17081, 3000, 7223, RedisInsightPort];

    public static IResourceBuilder<T> WithTailnetUrls<T>(this IResourceBuilder<T> builder, string? tailnetHost)
        where T : IResourceWithEndpoints
    {
        if (string.IsNullOrWhiteSpace(tailnetHost))
        {
            return builder;
        }

        return builder.WithUrls(context =>
        {
            var tailnetUrls = new List<ResourceUrlAnnotation>();

            foreach (var url in context.Urls)
            {
                if (!TryResolve(url, out var uri)
                    || uri.Scheme != Uri.UriSchemeHttps
                    || !uri.IsLoopback
                    || !PublishedPorts.Contains(uri.Port))
                {
                    continue;
                }

                tailnetUrls.Add(new ResourceUrlAnnotation
                {
                    Url = new UriBuilder(uri) { Host = tailnetHost }.Uri.ToString(),
                    DisplayText = string.IsNullOrEmpty(url.DisplayText) ? null : $"{url.DisplayText} (tailnet)",
                    Endpoint = url.Endpoint,
                    DisplayOrder = (url.DisplayOrder ?? 0) + 1000
                });
            }

            foreach (var tailnetUrl in tailnetUrls)
            {
                context.Urls.Add(tailnetUrl);
            }
        });
    }

    private static bool TryResolve(ResourceUrlAnnotation url, out Uri uri)
    {
        if (Uri.TryCreate(url.Url, UriKind.Absolute, out uri!) && uri.Scheme.StartsWith(Uri.UriSchemeHttp))
        {
            return true;
        }

        return url.Endpoint is { IsAllocated: true } endpoint
            && Uri.TryCreate(new Uri(endpoint.Url), url.Url, out uri!);
    }
}
