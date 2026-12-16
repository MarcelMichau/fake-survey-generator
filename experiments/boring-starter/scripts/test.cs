#!/usr/bin/env -S dotnet --

using System.Diagnostics;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: dotnet scripts/test.cs -- <test project or pattern>... (e.g. 'tests/Modules/*/*.Tests'). Build first.");
    return 2;
}

var projects = args.SelectMany(Expand).Distinct().ToList();
if (projects.Count == 0)
{
    Console.WriteLine($"No test projects match {string.Join(' ', args)}.");
    return 0;
}

var github = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
var failed = false;
foreach (var project in projects)
{
    if (github)
    {
        Console.WriteLine($"::group::{project}");
    }

    var results = Path.Combine("artifacts", "coverage", Path.GetFileName(project));
    var status = Process.Run(new ProcessStartInfo("dotnet",
        ["test", "--project", project, "--no-build", "--coverage", "--coverage-output-format", "cobertura", "--results-directory", results]));
    failed |= status.ExitCode != 0;

    if (github)
    {
        Console.WriteLine("::endgroup::");
    }
}

return failed ? 1 : 0;

static IEnumerable<string> Expand(string pattern)
{
    if (!pattern.Contains('*'))
    {
        return [pattern];
    }

    IEnumerable<string> matches = ["."];
    foreach (var segment in pattern.Split('/', StringSplitOptions.RemoveEmptyEntries))
    {
        matches = segment.Contains('*')
            ? matches.SelectMany(directory => Directory.Exists(directory) ? Directory.GetDirectories(directory, segment) : [])
            : matches.Select(directory => Path.Combine(directory, segment));
    }

    return matches
        .Select(path => Path.GetRelativePath(".", path).Replace('\\', '/'))
        .Order(StringComparer.Ordinal);
}
