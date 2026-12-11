#!/usr/bin/env -S dotnet --
#:package System.CommandLine

using System.CommandLine;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var scopes = new Option<string[]>("--scope") { Description = "Delegated permission (scp) for a user caller, e.g. Orders.Read. Repeat for more.", AllowMultipleArgumentsPerToken = true };
var roles = new Option<string[]>("--role") { Description = "App role (roles) for a service caller: a permission plus .All, e.g. Orders.Read.All. Repeat for more.", AllowMultipleArgumentsPerToken = true };
var userRoles = new Option<string[]>("--user-role") { Description = "User role (roles) for a user caller, on top of --scope, e.g. Orders.Auditor. Repeat for more.", AllowMultipleArgumentsPerToken = true };
var claims = new Option<string[]>("--claim") { Description = "Extra claim for a user caller as name=value, e.g. email=dev@example.com. Repeat for more." };
var name = new Option<string>("--name") { Description = "The caller's name; its object ID (oid) is derived from it, so the same name is the same actor in the audit trail.", DefaultValueFactory = _ => "dev-user" };
var validFor = new Option<string>("--valid-for") { Description = "Lifetime, e.g. 8h or 7d.", DefaultValueFactory = _ => "7d" };
var whatIf = new Option<bool>("--what-if") { Description = "Print the dotnet user-jwts command; mint nothing." };

var root = new RootCommand("Mint a local development token for the API.") { scopes, roles, userRoles, claims, name, validFor, whatIf };
root.Validators.Add(result =>
{
    var requestedScopes = result.GetValue(scopes) ?? [];
    var requestedRoles = result.GetValue(roles) ?? [];
    var requestedUserRoles = result.GetValue(userRoles) ?? [];
    var requestedClaims = result.GetValue(claims) ?? [];
    if (requestedScopes.Length == 0 && requestedRoles.Length == 0)
    {
        result.AddError("Give at least one --scope (a user) or --role (a service).");
    }
    else if (requestedScopes.Length > 0 && requestedRoles.Length > 0)
    {
        result.AddError("A token is a user's (--scope) or a service's (--role), not both.");
    }

    foreach (var permission in requestedScopes.Concat(requestedRoles).Where(permission => !Permission.Format().IsMatch(permission)))
    {
        result.AddError($"'{permission}' isn't a permission: use <Module>.<Name>, e.g. Orders.Read.");
    }

    foreach (var role in requestedRoles.Where(role => !role.EndsWith(".All", StringComparison.Ordinal)))
    {
        result.AddError($"App roles are a permission plus .All: use --role {role}.All.");
    }

    if ((requestedUserRoles.Length > 0 || requestedClaims.Length > 0) && requestedScopes.Length == 0)
    {
        result.AddError("--user-role and --claim are for a user caller (--scope), not a service (--role).");
    }

    foreach (var role in requestedUserRoles)
    {
        if (role.EndsWith(".All", StringComparison.Ordinal))
        {
            result.AddError($"'{role}' is a service's app role: use --role for a service caller, and --user-role for a role like Orders.Auditor.");
        }
        else if (!Permission.Format().IsMatch(role))
        {
            result.AddError($"'{role}' isn't a user role: use <Module>.<Name>, e.g. Orders.Auditor.");
        }
    }

    foreach (var claim in requestedClaims)
    {
        if (!Claim.TryParse(claim, out var claimName, out _))
        {
            result.AddError($"'{claim}' isn't a claim: use name=value, e.g. email=dev@example.com.");
        }
        else if (Claim.Reserved.TryGetValue(claimName, out var instead))
        {
            result.AddError($"--claim can't set '{claimName}': {instead}.");
        }
    }
});

root.SetAction(parse =>
{
    var repository = Repository.Root();
    var apiProject = Directory.EnumerateFiles(Path.Combine(repository, "src", "Hosts"), "*.Api.csproj", SearchOption.AllDirectories).Single();
    var audience = Repository.DevelopmentAudience(Path.Combine(Path.GetDirectoryName(apiProject)!, "appsettings.Development.json"));
    var callerName = parse.GetValue(name)!;
    var requestedScopes = parse.GetValue(scopes) ?? [];
    var requestedRoles = parse.GetValue(roles) ?? [];
    var requestedUserRoles = parse.GetValue(userRoles) ?? [];
    var requestedClaims = parse.GetValue(claims) ?? [];

    List<string> arguments = ["user-jwts", "create", "--project", apiProject, "--audience", audience, "--name", callerName,
        "--claim", $"oid={Permission.ObjectIdFor(callerName)}", "--valid-for", parse.GetValue(validFor)!, "--output", "token"];
    if (requestedScopes.Length > 0)
    {
        arguments.AddRange(["--claim", $"scp={string.Join(' ', requestedScopes)}"]);
    }

    foreach (var role in requestedRoles.Concat(requestedUserRoles))
    {
        arguments.AddRange(["--role", role]);
    }

    foreach (var claim in requestedClaims)
    {
        arguments.AddRange(["--claim", claim]);
    }

    if (parse.GetValue(whatIf))
    {
        Console.WriteLine($"dotnet {string.Join(' ', arguments.Select(Quote))} --appsettings-file <temporary file>");
        return 0;
    }

    var settings = Path.Combine(Path.GetTempPath(), $"dev-token-{Guid.NewGuid():N}.json");
    try
    {
        File.WriteAllText(settings, "{}");
        arguments.AddRange(["--appsettings-file", settings]);
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        arguments.ForEach(start.ArgumentList.Add);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd().Trim();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0 || output.Length == 0)
        {
            Console.Error.WriteLine($"dotnet user-jwts failed ({process.ExitCode}): {error}{output}");
            return 1;
        }

        Console.WriteLine(output);
        Console.Error.WriteLine($"Token for {callerName} ({(requestedScopes.Length > 0 ? "user, scp" : "service, roles")}: " +
            $"{string.Join(' ', requestedScopes.Concat(requestedRoles).Concat(requestedUserRoles))}). Send it as: Authorization: Bearer <token>");
        return 0;
    }
    finally
    {
        File.Delete(settings);
    }
});

return root.Parse(args).Invoke();

static string Quote(string argument) => argument.Contains(' ', StringComparison.Ordinal) ? $"\"{argument}\"" : argument;

static partial class Permission
{
    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)+$")]
    public static partial Regex Format();

    public static Guid ObjectIdFor(string name)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"dev-token:{name}"));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}

static class Claim
{
    public static IReadOnlyDictionary<string, string> Reserved { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["oid"] = "it's derived from --name",
        ["sub"] = "it's derived from --name",
        ["scp"] = "use --scope",
        ["roles"] = "use --user-role (or --role for a service)",
        ["role"] = "use --user-role (or --role for a service)",
        ["aud"] = "the audience comes from the API's development settings",
        ["iss"] = "dotnet user-jwts sets the issuer",
    };

    public static bool TryParse(string claim, out string name, out string value)
    {
        var separator = claim.IndexOf('=', StringComparison.Ordinal);
        name = separator > 0 ? claim[..separator].Trim() : "";
        value = separator > 0 ? claim[(separator + 1)..] : "";
        return name.Length > 0 && value.Length > 0;
    }
}

static class Repository
{
    public static string Root()
    {
        var start = AppContext.GetData("EntryPointFileDirectoryPath") as string ?? Environment.CurrentDirectory;
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (directory.EnumerateFiles("*.slnx").Any())
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"No .slnx found above {start}; run the script from the repository.");
    }

    public static string DevelopmentAudience(string settingsFile)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(settingsFile), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return document.RootElement.GetProperty("Authentication").GetProperty("Schemes").GetProperty("Bearer").GetProperty("ValidAudiences")[0].GetString()
            ?? throw new InvalidOperationException($"{settingsFile} has no Authentication:Schemes:Bearer:ValidAudiences.");
    }
}
