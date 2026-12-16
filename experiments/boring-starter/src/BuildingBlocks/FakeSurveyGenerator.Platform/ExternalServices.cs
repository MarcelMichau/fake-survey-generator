using FakeSurveyGenerator.Modularity;

namespace FakeSurveyGenerator.Platform;

public static class ExternalServices
{
    public static IReadOnlyList<ExternalHttpService> Compose(IEnumerable<IModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        var services = new Dictionary<string, ExternalHttpService>(StringComparer.Ordinal);
        foreach (var module in modules)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var service in module.ExternalServices)
            {
                var name = service.Name;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 63 || !char.IsAsciiLetterLower(name[0])
                    || name.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-') || name.EndsWith('-')
                    || name.Contains("--", StringComparison.Ordinal) || !names.Add(name))
                {
                    throw new InvalidOperationException($"Invalid or duplicate external service '{name}' in '{module.Name}'. Use a unique lowercase DNS label.");
                }

                if (services.TryGetValue(name, out var existing))
                {
                    if (existing.RequiresSecrets != service.RequiresSecrets)
                    {
                        throw new InvalidOperationException($"Modules disagree on RequiresSecrets for '{name}'.");
                    }

                    services[name] = existing with
                    {
                        UseInApi = existing.UseInApi || service.UseInApi,
                        UseInWorker = existing.UseInWorker || service.UseInWorker,
                    };
                }
                else
                {
                    services.Add(name, service);
                }
            }

            foreach (var job in module.Jobs)
            {
                foreach (var name in job.ExternalServices)
                {
                    if (!names.Contains(name))
                    {
                        throw new InvalidOperationException($"Job '{job.Name}' needs '{name}'. Declare it in '{module.Name}' ExternalServices.");
                    }
                }
            }
        }

        return [.. services.Values];
    }

    public static Uri Origin(string name, string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0 || uri.PathAndQuery != "/" || uri.Fragment.Length != 0)
        {
            throw new InvalidOperationException($"Set ExternalServices:{name}:Url in AppHost to an HTTPS origin without credentials, path, query or fragment.");
        }

        return uri;
    }
}
