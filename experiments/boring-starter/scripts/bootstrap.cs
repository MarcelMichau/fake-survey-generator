#!/usr/bin/env -S dotnet --
#:package System.CommandLine
#:package Azure.Identity
#:package Azure.ResourceManager.Authorization
#:package Azure.ResourceManager.ManagedServiceIdentities
#:package Azure.ResourceManager.Resources
#:package Microsoft.Graph

using System.CommandLine;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.ResourceManager;
using Azure.ResourceManager.Authorization;
using Azure.ResourceManager.Authorization.Models;
using Azure.ResourceManager.ManagedServiceIdentities;
using Azure.ResourceManager.Resources;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;

var environment = new Option<string>("--environment") { Description = "Target environment: dev or prod.", Required = true };
environment.AcceptOnlyFromAmong("dev", "prod");
var subscription = new Option<Guid>("--subscription") { Description = "Azure subscription ID.", Required = true };
var location = new Option<string>("--location") { Description = "Azure region, e.g. westeurope.", Required = true };
var tenant = new Option<Guid?>("--tenant") { Description = "Entra tenant ID. Default: the subscription's tenant." };
var whatIf = new Option<bool>("--what-if") { Description = "Print the plan; change nothing." };
var checkRoles = new Option<bool>("--check-roles") { Description = "Only check that the deploy identity may assign every role the AppHost grants; change nothing. CI runs this before each deploy." };
var oidcSubject = new Option<string?>("--oidc-subject") { Description = "Exact OIDC subject the CI system presents for this environment. Default (GitHub): the repository's effective subject." };

var root = new RootCommand("One-time Azure and GitHub setup for an environment.")
{
    environment, subscription, location, tenant, whatIf, checkRoles, oidcSubject,
};

root.SetAction(async (parse, cancellationToken) =>
{
    var env = parse.GetValue(environment)!;
    var subscriptionId = parse.GetValue(subscription);
    var plan = new Plan(env, subscriptionId, parse.GetValue(location)!);

    Out.Step("Resolving the plan");
    var tenantId = parse.GetValue(tenant) ?? await Arm.TenantOfAsync(subscriptionId, cancellationToken);
    Out.Detail($"tenant {tenantId}{(parse.GetValue(tenant) is null ? " (the subscription's)" : "")}");
    if (parse.GetValue(checkRoles))
    {
        return await CheckRolesAsync(plan, tenantId, cancellationToken);
    }

    var subject = parse.GetValue(oidcSubject);
    if (subject is null)
    {
        Out.Warn("Pass --oidc-subject: the exact subject your CI system's OIDC token carries for this environment.");
        return 1;
    }

    Out.Detail($"OIDC subject {subject}");
    var published = AspireRoles.Published(env);
    var roles = published.Roles;
    var whatIfOnly = parse.GetValue(whatIf);
    var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions { TenantId = tenantId.ToString() });
    var arm = new ArmClient(credential, subscriptionId.ToString());
    var roleName = whatIfOnly ? Plan.RoleName : await Arm.RoleNamesAsync(arm, subscriptionId, roles, cancellationToken);
    Out.Detail($"roles the AppHost grants ({roles.Count}): {string.Join(", ", roles.Select(roleName))}");
    Out.Detail($"resource providers it needs ({published.ResourceProviders.Count}): {string.Join(", ", published.ResourceProviders)}");
    plan.Print(subject, roles);
    if (whatIfOnly)
    {
        Out.Step("What-if: nothing was changed.");
        return 0;
    }

    var sub = arm.GetSubscriptionResource(SubscriptionResource.CreateResourceIdentifier(subscriptionId.ToString()));

    Out.Step($"1. Resource providers and resource group {plan.ResourceGroup}");
    await Arm.EnsureProvidersRegisteredAsync(sub, published.ResourceProviders, cancellationToken);
    var group = (await sub.GetResourceGroups().CreateOrUpdateAsync(WaitUntil.Completed, plan.ResourceGroup,
        new ResourceGroupData(new AzureLocation(plan.Location)) { Tags = { ["app"] = Plan.AppName, ["environment"] = env } }, cancellationToken)).Value;

    Out.Step($"2. Deploy identity {plan.IdentityName} and its federated credential");
    var identity = (await group.GetUserAssignedIdentities().CreateOrUpdateAsync(WaitUntil.Completed, plan.IdentityName,
        new UserAssignedIdentityData(new AzureLocation(plan.Location)), cancellationToken)).Value;
    await Arm.PutFederatedCredentialAsync(credential, identity.Id, subject, cancellationToken);
    var principalId = identity.Data.PrincipalId!.Value;
    var clientId = identity.Data.ClientId!.Value;
    Out.Detail($"client ID {clientId}, principal ID {principalId}");

    Out.Step("3. Azure RBAC on the resource group");
    var condition = Plan.RoleAssignmentCondition(roles);
    await Arm.EnsureRoleAssignmentAsync(group, subscriptionId, principalId, Plan.Contributor, condition: null, cancellationToken);
    await Arm.EnsureRoleAssignmentAsync(group, subscriptionId, principalId, Plan.RbacAdministrator, condition, cancellationToken);

    Out.Step("4. Microsoft Graph: Application.ReadWrite.OwnedBy");
    using var graph = new GraphServiceClient(credential, ["https://graph.microsoft.com/.default"]);
    var graphRoleGranted = await Entra.EnsureOwnedByAsync(graph, principalId, tenantId, cancellationToken);

    Out.Step("5. Deploy variables (none is a secret)");
    var variables = plan.Variables(clientId, tenantId);
    foreach (var (name, value) in variables)
    {
        Out.Detail($"{name} = {value}");
    }

    Out.Step("6. Waiting until the role assignments are visible (Azure RBAC and Entra are eventually consistent)");
    var visible = await Arm.WaitForRoleAssignmentsAsync(group, principalId, [Plan.Contributor, Plan.RbacAdministrator], cancellationToken)
        && (!graphRoleGranted || await Entra.WaitForOwnedByAsync(graph, principalId, cancellationToken));
    if (!visible)
    {
        Out.Warn("Propagation is still pending. Wait a few minutes before the first deploy; rerunning this script is safe.");
    }

    Out.Step("Done");
    Out.Detail($"{env}: resource group {plan.ResourceGroup}, deploy identity {plan.IdentityName} ({clientId}).");
    Out.Detail($"Next: deploy with `aspire deploy --environment {env} --non-interactive` from CI, logged in as the deploy identity.");
    return 0;
});

return await root.Parse(args).InvokeAsync();

static async Task<int> CheckRolesAsync(Plan plan, Guid tenantId, CancellationToken cancellationToken)
{
    var roles = AspireRoles.Published(plan.Environment).Roles;
    var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions { TenantId = tenantId.ToString() });
    var arm = new ArmClient(credential, plan.Subscription.ToString());
    var group = arm.GetResourceGroupResource(ResourceGroupResource.CreateResourceIdentifier(plan.Subscription.ToString(), plan.ResourceGroup));
    var identity = (await group.GetUserAssignedIdentityAsync(plan.IdentityName, cancellationToken)).Value;
    var allowed = await Arm.AllowedRolesAsync(group, identity.Data.PrincipalId!.Value, cancellationToken);
    var roleName = await Arm.RoleNamesAsync(arm, plan.Subscription, roles, cancellationToken);

    var missing = roles.Where(role => !allowed.Contains(role)).ToList();
    if (missing.Count == 0)
    {
        Out.Step($"The deploy identity may assign all {roles.Count} roles the AppHost grants.");
        return 0;
    }

    foreach (var role in missing)
    {
        Out.Warn($"The AppHost grants {roleName(role)} ({role}), which {plan.IdentityName} may not assign.");
    }

    Out.Warn($"Rerun `dotnet scripts/bootstrap.cs -- --environment {plan.Environment} ...` as someone who can assign roles, then deploy again.");
    return 1;
}

sealed record Plan(string Environment, Guid Subscription, string Location)
{
    public static readonly string AppName = "FakeSurveyGenerator".ToLowerInvariant().Replace('.', '-');

    public const string Contributor = "b24988ac-6180-42a0-ab88-20f7382dd24c";
    public const string RbacAdministrator = "f58310d9-a9f6-439a-9e8d-f62e7b41a168";

    public string ResourceGroup => $"rg-{AppName}-{Environment}";

    public static string RoleName(string id) => id switch
    {
        "0ad04412-c4d5-4796-b79c-f76d14c8d402" => "Durable Task Data Contributor",
        "3913510d-42f4-4e42-8a64-420c390055eb" => "Monitoring Metrics Publisher",
        "4633458b-17de-408a-b874-0445c86b69e6" => "Key Vault Secrets User",
        "4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0" => "Azure Service Bus Data Receiver",
        "516239f1-63e1-4d78-a4de-a74fb236a071" => "App Configuration Data Reader",
        "5ae67dd6-50cb-40e7-96ff-dc2bfa4b606b" => "App Configuration Data Owner",
        "69566ab7-960f-475b-8e7c-b3118f30c6bd" => "Storage File Data Privileged Contributor",
        "69a216fc-b8fb-44d8-bc22-1f3c2cd27a39" => "Azure Service Bus Data Sender",
        "7f951dda-4ed3-4680-a7ca-43fe172d538d" => "AcrPull",
        "a97b65f3-24c7-4388-baec-2e87135dc908" => "Cognitive Services User",
        _ => id,
    };

    public string IdentityName => $"id-{AppName}-{Environment}-deploy";

    public static string RoleAssignmentCondition(IReadOnlyCollection<string> roles)
    {
        var list = string.Join(", ", roles);
        return $"((!(ActionMatches{{'Microsoft.Authorization/roleAssignments/write'}})) OR " +
               $"(@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {{{list}}})) AND " +
               $"((!(ActionMatches{{'Microsoft.Authorization/roleAssignments/delete'}})) OR " +
               $"(@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {{{list}}}))";
    }

    public Dictionary<string, string> Variables(Guid clientId, Guid tenantId) => new()
    {
        ["AZURE_CLIENT_ID"] = clientId.ToString(),
        ["AZURE_TENANT_ID"] = tenantId.ToString(),
        ["AZURE_SUBSCRIPTION_ID"] = Subscription.ToString(),
        ["Azure__SubscriptionId"] = Subscription.ToString(),
        ["Azure__TenantId"] = tenantId.ToString(),
        ["Azure__Location"] = Location,
        ["Azure__ResourceGroup"] = ResourceGroup,
    };

    public void Print(string subject, IReadOnlyCollection<string> roles)
    {
        Out.Step($"Plan for {Environment}");
        Out.Detail($"1. the resource providers above, registered on subscription {Subscription}; resource group {ResourceGroup} in {Location}");
        Out.Detail($"2. managed identity {IdentityName}; federated credential 'github' for {subject}");
        Out.Detail($"3. Contributor and Role Based Access Control Administrator on {ResourceGroup}; the latter may assign/delete only the {roles.Count} roles above");
        Out.Detail("4. Microsoft Graph Application.ReadWrite.OwnedBy for the identity (needs an admin)");
        Out.Detail($"5. deploy variables {string.Join(", ", Variables(Guid.Empty, Guid.Empty).Keys)}");
        Out.Detail("6. waits until the assignments are visible");
    }
}

sealed record PublishedModel(IReadOnlyList<string> Roles, IReadOnlyList<string> ResourceProviders);

static partial class AspireRoles
{
    [GeneratedRegex(@"^resource \w+ '(?<namespace>Microsoft\.[A-Za-z]+)/", RegexOptions.Multiline)]
    private static partial Regex ResourceType();

    [GeneratedRegex(@"roleDefinitions',\s*'(?<id>[0-9a-fA-F-]{36})'")]
    private static partial Regex RoleDefinition();

    [GeneratedRegex(@"roleDefinitionId:")]
    private static partial Regex RoleDefinitionProperty();

    public static PublishedModel Published(string environment)
    {
        var appHost = Directory.EnumerateFiles(Path.Combine(Repository.Root(), "src", "Hosts"), "*.AppHost.csproj", SearchOption.AllDirectories).Single();
        var output = Directory.CreateTempSubdirectory("bootstrap-publish-");
        try
        {
            Shell.Run("dotnet", ["tool", "run", "aspire", "publish", "--apphost", appHost, "--environment", environment, "--output-path", output.FullName, "--non-interactive"]);
            var bicep = output.EnumerateFiles("*.bicep", SearchOption.AllDirectories).Select(file => File.ReadAllText(file.FullName)).ToList();
            var roles = bicep.SelectMany(text => RoleDefinition().Matches(text)).Select(match => match.Groups["id"].Value.ToLowerInvariant()).Distinct().Order().ToList();
            var assignments = bicep.Sum(text => RoleDefinitionProperty().Count(text));
            var literal = bicep.Sum(text => RoleDefinition().Count(text));
            if (roles.Count == 0 || literal < assignments)
            {
                throw new InvalidOperationException(
                    $"aspire publish produced {assignments} role assignment(s) but only {literal} with a literal role definition ID; the condition can't be derived.");
            }

            var providers = bicep.SelectMany(text => ResourceType().Matches(text)).Select(match => match.Groups["namespace"].Value)
                .Where(name => !name.Equals("Microsoft.Graph", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            return new PublishedModel(roles, providers);
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }
}

static class Arm
{
    public static async Task<Func<string, string>> RoleNamesAsync(ArmClient arm, Guid subscription, IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            try
            {
                var id = new ResourceIdentifier($"/subscriptions/{subscription}/providers/Microsoft.Authorization/roleDefinitions/{role}");
                names[role] = (await arm.GetAuthorizationRoleDefinitionResource(id).GetAsync(cancellationToken)).Value.Data.RoleName;
            }
            catch (Exception error) when (error is RequestFailedException or AuthenticationFailedException)
            {
                return Plan.RoleName;
            }
        }

        return role => names.GetValueOrDefault(role) ?? Plan.RoleName(role);
    }

    public static async Task EnsureProvidersRegisteredAsync(SubscriptionResource subscription, IEnumerable<string> providers, CancellationToken cancellationToken)
    {
        foreach (var name in providers)
        {
            var provider = (await subscription.GetResourceProviderAsync(name, cancellationToken: cancellationToken)).Value;
            if (string.Equals(provider.Data.RegistrationState, "Registered", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Out.Detail($"registering {name}");
            await provider.RegisterAsync(cancellationToken: cancellationToken);
            var deadline = DateTimeOffset.UtcNow.AddMinutes(10);
            while (!string.Equals((await subscription.GetResourceProviderAsync(name, cancellationToken: cancellationToken)).Value.Data.RegistrationState,
                       "Registered", StringComparison.OrdinalIgnoreCase))
            {
                if (DateTimeOffset.UtcNow > deadline)
                {
                    throw new TimeoutException($"{name} is still registering after 10 minutes; rerun the script later.");
                }

                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            }
        }
    }

    public const string GitHubIssuer = "https://token.actions.githubusercontent.com";

    public static async Task PutFederatedCredentialAsync(TokenCredential credential, ResourceIdentifier identity, string subject, CancellationToken cancellationToken)
    {
        var token = await credential.GetTokenAsync(new TokenRequestContext(["https://management.azure.com/.default"]), cancellationToken);
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Put,
            $"https://management.azure.com{identity}/federatedIdentityCredentials/github?api-version=2023-01-31");
        request.Headers.Authorization = new("Bearer", token.Token);
        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            properties = new { issuer = GitHubIssuer, subject, audiences = new[] { "api://AzureADTokenExchange" } },
        }), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Creating the federated credential failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }
    }

    public static async Task<Guid> TenantOfAsync(Guid subscription, CancellationToken cancellationToken)
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync($"https://management.azure.com/subscriptions/{subscription}?api-version=2022-12-01", cancellationToken);
        var challenge = response.Headers.WwwAuthenticate.ToString();
        var match = Regex.Match(challenge, @"authorization_uri=""https://[^/]+/(?<tenant>[0-9a-fA-F-]{36})""");
        return response.StatusCode == HttpStatusCode.Unauthorized && match.Success
            ? Guid.Parse(match.Groups["tenant"].Value)
            : throw new InvalidOperationException($"Couldn't resolve the tenant of subscription {subscription}; pass --tenant.");
    }

    public static async Task EnsureRoleAssignmentAsync(
        ResourceGroupResource group, Guid subscription, Guid principalId, string role, string? condition, CancellationToken cancellationToken)
    {
        var roleDefinitionId = new ResourceIdentifier($"/subscriptions/{subscription}/providers/Microsoft.Authorization/roleDefinitions/{role}");
        var existing = await FindAsync(group, principalId, role, cancellationToken);
        if (existing is not null && existing.Data.Condition == condition)
        {
            Out.Detail($"{Name(role)}: already assigned");
            return;
        }

        var content = new RoleAssignmentCreateOrUpdateContent(roleDefinitionId, principalId)
        {
            PrincipalType = RoleManagementPrincipalType.ServicePrincipal,
            Condition = condition,
            ConditionVersion = condition is null ? null : "2.0",
        };
        var name = existing?.Data.Name ?? DeterministicGuid($"{group.Id}/{principalId}/{role}").ToString();
        await Retry.OnAsync(
            () => group.GetRoleAssignments().CreateOrUpdateAsync(WaitUntil.Completed, name, content, cancellationToken),
            exception => exception is RequestFailedException { ErrorCode: "PrincipalNotFound" },
            cancellationToken);
        Out.Detail($"{Name(role)}: {(existing is null ? "assigned" : "condition updated")}");
    }

    public static async Task<HashSet<string>> AllowedRolesAsync(ResourceGroupResource group, Guid principalId, CancellationToken cancellationToken)
    {
        var assignment = await FindAsync(group, principalId, Plan.RbacAdministrator, cancellationToken);
        return [.. Regex.Matches(assignment?.Data.Condition ?? "", "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
            .Select(match => match.Value.ToLowerInvariant())];
    }

    public static async Task<bool> WaitForRoleAssignmentsAsync(ResourceGroupResource group, Guid principalId, string[] roles, CancellationToken cancellationToken) =>
        await Retry.UntilAsync(async () =>
        {
            foreach (var role in roles)
            {
                if (await FindAsync(group, principalId, role, cancellationToken) is null)
                {
                    return false;
                }
            }

            return true;
        }, TimeSpan.FromMinutes(5), cancellationToken);

    private static async Task<RoleAssignmentResource?> FindAsync(ResourceGroupResource group, Guid principalId, string role, CancellationToken cancellationToken)
    {
        await foreach (var assignment in group.GetRoleAssignments().GetAllAsync($"principalId eq '{principalId}'", cancellationToken: cancellationToken))
        {
            if (string.Equals(assignment.Data.Scope, group.Id.ToString(), StringComparison.OrdinalIgnoreCase) && assignment.Data.RoleDefinitionId.Name.Equals(role, StringComparison.OrdinalIgnoreCase))
            {
                return assignment;
            }
        }

        return null;
    }

    private static string Name(string role) => role == Plan.Contributor ? "Contributor" : "Role Based Access Control Administrator (conditioned)";

    private static Guid DeterministicGuid(string seed) => new(SHA256.HashData(Encoding.UTF8.GetBytes(seed)).AsSpan(0, 16));
}

static class Entra
{
    private const string GraphAppId = "00000003-0000-0000-c000-000000000000";
    private const string OwnedBy = "Application.ReadWrite.OwnedBy";

    public static async Task<bool> EnsureOwnedByAsync(GraphServiceClient graph, Guid principalId, Guid tenantId, CancellationToken cancellationToken)
    {
        var (resourceId, appRoleId) = await GraphRoleAsync(graph, cancellationToken);
        if (await HasAsync(graph, principalId, resourceId, appRoleId, cancellationToken))
        {
            Out.Detail($"{OwnedBy}: already granted");
            return true;
        }

        try
        {
            await Retry.OnAsync(
                () => graph.ServicePrincipals[principalId.ToString()].AppRoleAssignments.PostAsync(
                    new AppRoleAssignment { PrincipalId = principalId, ResourceId = resourceId, AppRoleId = appRoleId }, cancellationToken: cancellationToken),
                exception => exception is ODataError { ResponseStatusCode: 404 or 400 },
                cancellationToken);
            Out.Detail($"{OwnedBy}: granted");
            return true;
        }
        catch (ODataError error) when (error.ResponseStatusCode == 403)
        {
            Out.Warn($"You can't grant {OwnedBy}; ask an Entra admin (Privileged Role Administrator or Global Administrator) to run:");
            Out.Detail($"az rest --method post --url https://graph.microsoft.com/v1.0/servicePrincipals/{principalId}/appRoleAssignments " +
                       $"--body '{{\"principalId\":\"{principalId}\",\"resourceId\":\"{resourceId}\",\"appRoleId\":\"{appRoleId}\"}}'  # tenant {tenantId}");
            Out.Detail("Until then deploys fail when they create or update the Entra app registrations.");
            return false;
        }
    }

    public static async Task<bool> WaitForOwnedByAsync(GraphServiceClient graph, Guid principalId, CancellationToken cancellationToken)
    {
        var (resourceId, appRoleId) = await GraphRoleAsync(graph, cancellationToken);
        return await Retry.UntilAsync(() => HasAsync(graph, principalId, resourceId, appRoleId, cancellationToken), TimeSpan.FromMinutes(5), cancellationToken);
    }

    private static async Task<(Guid ResourceId, Guid AppRoleId)> GraphRoleAsync(GraphServiceClient graph, CancellationToken cancellationToken)
    {
        var graphPrincipal = await graph.ServicePrincipalsWithAppId(GraphAppId).GetAsync(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Microsoft Graph's service principal wasn't found.");
        var role = graphPrincipal.AppRoles!.Single(appRole => appRole.Value == OwnedBy);
        return (Guid.Parse(graphPrincipal.Id!), role.Id!.Value);
    }

    private static async Task<bool> HasAsync(GraphServiceClient graph, Guid principalId, Guid resourceId, Guid appRoleId, CancellationToken cancellationToken)
    {
        try
        {
            var assignments = await graph.ServicePrincipals[principalId.ToString()].AppRoleAssignments.GetAsync(cancellationToken: cancellationToken);
            return assignments?.Value?.Any(assignment => assignment.ResourceId == resourceId && assignment.AppRoleId == appRoleId) == true;
        }
        catch (ODataError error) when (error.ResponseStatusCode == 404)
        {
            return false;
        }
    }
}

static class Retry
{
    public static async Task OnAsync<T>(Func<Task<T>> action, Func<Exception, bool> transient, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await action();
                return;
            }
            catch (Exception exception) when (attempt < 12 && transient(exception))
            {
                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            }
        }
    }

    public static async Task<bool> UntilAsync(Func<Task<bool>> condition, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < timeout)
        {
            if (await condition())
            {
                return true;
            }

            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
        }

        return false;
    }
}

static class Shell
{
    public static string Run(string fileName, IEnumerable<string> arguments, string? input = null)
    {
        var start = new ProcessStartInfo(fileName) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input is not null };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException($"Couldn't start {fileName}.");
        if (input is not null)
        {
            process.StandardInput.Write(input);
            process.StandardInput.Close();
        }

        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0
            ? output
            : throw new InvalidOperationException($"{fileName} {string.Join(' ', start.ArgumentList)} failed ({process.ExitCode}): {error.Result.Trim()}");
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
}

static class Out
{
    public static void Step(string text) => Console.WriteLine($"==> {text}");

    public static void Detail(string text) => Console.WriteLine($"    {text}");

    public static void Warn(string text) => Console.WriteLine($"  ! {text}");
}
