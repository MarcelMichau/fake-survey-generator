using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.Hosting;

public static class SharedSettings
{
    public const string SectionName = "SharedSettings";

    public const string EnvironmentsKey = "Environments";

    public static IReadOnlyList<string> EnvironmentNames { get; } = ["Development", "Testing", "Dev", "Prod"];

    public static IReadOnlyList<KeyValuePair<string, string>> For(IConfiguration appHostConfiguration, string environmentName)
    {
        ArgumentNullException.ThrowIfNull(appHostConfiguration);
        ArgumentException.ThrowIfNullOrWhiteSpace(environmentName);

        var section = appHostConfiguration.GetSection(SectionName);
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in section.AsEnumerable(makePathsRelative: true))
        {
            if (value is not null && !key.StartsWith(EnvironmentsKey + ConfigurationPath.KeyDelimiter, StringComparison.OrdinalIgnoreCase))
            {
                settings[key] = value;
            }
        }

        foreach (var (key, value) in section.GetSection(ConfigurationPath.Combine(EnvironmentsKey, environmentName)).AsEnumerable(makePathsRelative: true))
        {
            if (value is not null)
            {
                settings[key] = value;
            }
        }

        return [.. settings.OrderBy(pair => pair.Key, StringComparer.Ordinal)];
    }

    public static string EnvironmentVariableName(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key.Replace(ConfigurationPath.KeyDelimiter, "__", StringComparison.Ordinal);
    }
}
