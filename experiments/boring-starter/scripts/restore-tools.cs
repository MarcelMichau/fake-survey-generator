#!/usr/bin/env -S dotnet --

using System.Diagnostics;
using System.Text.RegularExpressions;

Environment.SetEnvironmentVariable("DOTNET_CLI_UI_LANGUAGE", "en-US");
string[] restore = ["tool", "restore", .. args];

var log = Path.GetTempFileName();
int exitCode;
try
{
    using (var output = File.OpenHandle(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
    using (var input = File.OpenNullHandle())
    {
        exitCode = Process.Run(new ProcessStartInfo("dotnet", restore) { StandardInputHandle = input, StandardOutputHandle = output, StandardErrorHandle = output }).ExitCode;
    }

    var text = File.ReadAllText(log);
    Console.Write(text);
    if (exitCode == 0)
    {
        return 0;
    }

    var mismatch = new Regex(@"The command ""([^""]+)"" specified in the tool manifest file is not contained in the package with Package Id \S+\. The commands contained in the package are (.+)\.");
    var misattributed = text.Split('\n')
        .Select(line => mismatch.Match(line.TrimEnd('\r')))
        .Any(match => match.Success
            && match.Groups[2].Value != match.Groups[1].Value
            && text.Contains($"Available commands: {match.Groups[2].Value}", StringComparison.Ordinal));
    if (!misattributed)
    {
        return exitCode;
    }
}
finally
{
    File.Delete(log);
}

Console.WriteLine("Retrying .NET tool restore after the SDK reported another tool's commands (dotnet/sdk#53783).");
return Process.Run(new ProcessStartInfo("dotnet", restore)).ExitCode;
