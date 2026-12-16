using System.Diagnostics;

static class Shell
{
    public static string Run(string fileName, IReadOnlyList<string> arguments, string? input = null)
    {
        var (exitCode, output, error) = Capture(fileName, arguments, input);
        return exitCode == 0
            ? output
            : throw new InvalidOperationException($"{fileName} {string.Join(' ', arguments)} failed ({exitCode}): {error.Trim()}");
    }

    public static (int ExitCode, string Output, string Error) Capture(string fileName, IReadOnlyList<string> arguments, string? input = null)
    {
        var start = new ProcessStartInfo(fileName) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input is not null };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Couldn't start {fileName}.");
        if (input is not null)
        {
            process.StandardInput.Write(input);
            process.StandardInput.Close();
        }

        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, error.GetAwaiter().GetResult());
    }
}
