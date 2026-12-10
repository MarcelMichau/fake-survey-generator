#!/usr/bin/env -S dotnet --
#:package System.CommandLine
#:package Azure.Identity
#:project ../src/Modules/FakeSurveyGenerator.Modules/FakeSurveyGenerator.Modules.csproj

using System.CommandLine;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Azure.Core;
using Azure.Identity;
using FakeSurveyGenerator.Modules;

var environment = new Option<string>("--environment") { Description = "Target environment.", DefaultValueFactory = _ => "dev" };
var subscription = new Option<Guid>("--subscription") { Description = "Workforce subscription that holds and bills the tenant.", Required = true };
var countryCode = new Option<string>("--country-code") { Description = "Tenant country; decides the data location and can't change.", DefaultValueFactory = _ => "ZA" };
var dataLocation = new Option<string>("--data-location") { Description = "External ID geography for the country.", DefaultValueFactory = _ => "Europe" };
var appOrigin = new Option<string>("--app-origin") { Description = "The deployed API origin that serves the UI and the API docs.", Required = true };
var envFile = new Option<FileInfo>("--env-file") { Description = "Where to write the AppHost parameters for `aspire deploy`.", Required = true };
var email = new Option<string>("--email") { Description = "The External ID user's email address. Reserved domains such as example.com can't sign in.", Required = true };
var displayName = new Option<string>("--display-name") { Description = "The new user's display name.", Required = true };
var passwordFile = new Option<FileInfo>("--password-file") { Description = "Where to write the new user's generated password.", Required = true };

var setup = new Command("setup", "Create the tenant if needed, then register the API, UI and docs apps and the sign-up flow. Safe to rerun.")
{
    environment, subscription, countryCode, dataLocation, appOrigin, envFile,
};
setup.SetAction(async (parse, cancellationToken) =>
{
    if (!Uri.TryCreate(parse.GetValue(appOrigin), UriKind.Absolute, out var appUri) || appUri.Scheme != Uri.UriSchemeHttps)
    {
        Console.Error.WriteLine("--app-origin must be an absolute https URL.");
        return 1;
    }

    var origin = appUri.GetLeftPart(UriPartial.Authority);
    var plan = new Plan(parse.GetValue(environment)!, parse.GetValue(subscription));
    var tenant = await Tenant.EnsureAsync(plan, parse.GetValue(countryCode)!, parse.GetValue(dataLocation)!, cancellationToken);
    using var graph = await Graph.SignInAsync(tenant.TenantId, cancellationToken);

    Out.Step("2. API registration");
    var api = await Registrations.EnsureApiAsync(graph, plan, cancellationToken);
    Out.Step("3. UI and docs registrations with admin consent");
    var ui = await Registrations.EnsureClientAsync(graph, plan.UiName, $"{plan.DisplayName} UI", $"{origin}/", api, Registrations.UserScopes, cancellationToken);
    var docs = await Registrations.EnsureClientAsync(graph, plan.DocsName, $"{plan.DisplayName} API docs", $"{origin}/scalar/", api, ModuleCatalog.Permissions, cancellationToken);
    Out.Step("4. Email and password sign-up flow");
    await Registrations.EnsureSignUpFlowAsync(graph, plan, [ui.AppId, docs.AppId], cancellationToken);

    Out.Step("5. AppHost parameters (none is a secret)");
    string[] lines =
    [
        $"export Parameters__external_id_tenant_id={tenant.TenantId}",
        $"export Parameters__external_id_subdomain={tenant.Subdomain}",
        $"export Parameters__external_id_api_client_id={api.AppId}",
        $"export Parameters__external_id_ui_client_id={ui.AppId}",
        $"export Parameters__external_id_docs_client_id={docs.AppId}",
    ];
    var file = parse.GetValue(envFile)!;
    await File.WriteAllLinesAsync(file.FullName, lines, cancellationToken);
    Out.Detail($"wrote {file.FullName}; source it before `aspire deploy`.");
    return 0;
});

var assignAuditor = new Command("assign-auditor", "Assign the auditor role to an External ID user.") { environment, subscription, email };
assignAuditor.SetAction(async (parse, cancellationToken) =>
{
    var plan = new Plan(parse.GetValue(environment)!, parse.GetValue(subscription));
    var tenant = await Tenant.FindAsync(plan, cancellationToken) ?? throw new InvalidOperationException("The tenant doesn't exist; run setup first.");
    using var graph = await Graph.SignInAsync(tenant.TenantId, cancellationToken);
    var api = await Registrations.EnsureApiAsync(graph, plan, cancellationToken);
    var user = await Users.FindAsync(graph, parse.GetValue(email)!, cancellationToken) ?? throw new InvalidOperationException("No user has that email address.");
    foreach (var role in ModuleCatalog.UserRoles)
    {
        await Users.EnsureAppRoleAsync(graph, user, api, role, cancellationToken);
        Out.Detail($"{role} assigned");
    }

    return 0;
});

var createUser = new Command("create-user", "Create an email and password user without any role.")
{
    environment, subscription, email, displayName, passwordFile,
};
createUser.SetAction(async (parse, cancellationToken) =>
{
    var plan = new Plan(parse.GetValue(environment)!, parse.GetValue(subscription));
    var tenant = await Tenant.FindAsync(plan, cancellationToken) ?? throw new InvalidOperationException("The tenant doesn't exist; run setup first.");
    using var graph = await Graph.SignInAsync(tenant.TenantId, cancellationToken);
    var file = parse.GetValue(passwordFile)!;
    var id = await Users.CreateAsync(graph, tenant.Domain, parse.GetValue(email)!, parse.GetValue(displayName)!, file, cancellationToken);
    Out.Detail($"created {id}; password in {file.FullName}");
    return 0;
});

var teardown = new Command("teardown", "Empty the tenant, delete it and its resource group.") { environment, subscription };
teardown.SetAction(async (parse, cancellationToken) =>
{
    var plan = new Plan(parse.GetValue(environment)!, parse.GetValue(subscription));
    if (await Tenant.FindAsync(plan, cancellationToken) is { } tenant)
    {
        using var graph = await Graph.SignInAsync(tenant.TenantId, cancellationToken);
        await Teardown.EmptyAsync(graph, cancellationToken);
        Out.Step($"Deleting {tenant.Domain}");
        await Az.RunAsync(["resource", "delete", "--subscription", plan.Subscription.ToString(), "--ids", tenant.ResourceId, "--api-version", "2023-05-17-preview"], cancellationToken);
    }

    Out.Step($"Deleting {plan.ResourceGroup}");
    await Az.RunAsync(["group", "delete", "--subscription", plan.Subscription.ToString(), "--name", plan.ResourceGroup, "--yes"], cancellationToken);
    var left = await Tenant.FindAsync(plan, cancellationToken);
    Out.Step(left is null ? "The tenant and its resource group are gone." : $"{left.Domain} still exists.");
    return left is null ? 0 : 1;
});

return await new RootCommand("External ID tenant for an environment.") { setup, assignAuditor, createUser, teardown }.Parse(args).InvokeAsync();

sealed record Plan(string Environment, Guid Subscription)
{
    public const string AppName = "fakesurveygenerator";

    public string ResourceGroup => $"rg-{AppName}-{Environment}-identity";

    public string DisplayName => $"{AppName} ({Environment})";

    public string ApiName => $"{AppName}-api-{Environment}";

    public string UiName => $"{AppName}-ui-{Environment}";

    public string DocsName => $"{AppName}-docs-{Environment}";

    public string SignUpFlowName => $"{AppName}-{Environment}-sign-up";
}

sealed record TenantInfo(string ResourceId, string Domain, string TenantId)
{
    public string Subdomain => Domain.Split('.')[0];
}

static class Tenant
{
    public static async Task<TenantInfo> EnsureAsync(Plan plan, string countryCode, string dataLocation, CancellationToken cancellationToken)
    {
        Out.Step("1. External ID tenant");
        if (await FindAsync(plan, cancellationToken) is { } existing)
        {
            Out.Detail($"{existing.Domain} ({existing.TenantId}) exists");
            return existing;
        }

        await Az.RunAsync([
            "deployment", "sub", "create", "--subscription", plan.Subscription.ToString(), "--name", $"fsg-external-id-{plan.Environment}",
            "--location", "southafricanorth", "--template-file", Path.Combine(Paths.Root, "infra", "external-id", "main.bicep"),
            "--parameters", $"environmentName={plan.Environment}", $"countryCode={countryCode}", $"dataLocation={dataLocation}",
        ], cancellationToken);
        var created = await FindAsync(plan, cancellationToken) ?? throw new InvalidOperationException("The tenant deployment finished without a tenant.");
        Out.Detail($"created {created.Domain} ({created.TenantId})");
        return created;
    }

    public static async Task<TenantInfo?> FindAsync(Plan plan, CancellationToken cancellationToken)
    {
        var json = await Az.RunAsync([
            "resource", "list", "--subscription", plan.Subscription.ToString(), "--resource-group", plan.ResourceGroup,
            "--resource-type", "Microsoft.AzureActiveDirectory/ciamDirectories", "--query", "[].id", "-o", "json",
        ], cancellationToken, allowFailure: true);
        if (json is null || JsonNode.Parse(json)?.AsArray() is not [{ } first, ..])
        {
            return null;
        }

        var id = first.GetValue<string>();
        var resource = JsonNode.Parse((await Az.RunAsync(["resource", "show", "--subscription", plan.Subscription.ToString(), "--ids", id, "--api-version", "2023-05-17-preview", "-o", "json"], cancellationToken))!)!;
        return new TenantInfo(id, resource["name"]!.GetValue<string>(), resource["properties"]!["tenantId"]!.GetValue<string>());
    }
}

static class Registrations
{
    public static readonly IReadOnlyList<string> UserScopes = [.. ModuleCatalog.Permissions.Where(permission => !permission.Contains(".Audit.", StringComparison.Ordinal))];

    private const string GraphAppId = "00000003-0000-0000-c000-000000000000";

    public static async Task<App> EnsureApiAsync(Graph graph, Plan plan, CancellationToken cancellationToken)
    {
        var scopes = new JsonArray([.. ModuleCatalog.Permissions.Select(permission => (JsonNode)new JsonObject
        {
            ["id"] = Ids.For(plan.ApiName, "scope", permission),
            ["value"] = permission,
            ["type"] = "Admin",
            ["isEnabled"] = true,
            ["adminConsentDisplayName"] = permission,
            ["adminConsentDescription"] = $"Allows {permission} on behalf of the signed-in user.",
        })]);
        var roles = new JsonArray([.. ModuleCatalog.UserRoles.Select(role => (JsonNode)new JsonObject
        {
            ["id"] = Ids.For(plan.ApiName, "role", role),
            ["value"] = role,
            ["displayName"] = role,
            ["description"] = $"Assigned users hold {role}.",
            ["allowedMemberTypes"] = new JsonArray("User"),
            ["isEnabled"] = true,
        })]);
        var app = await graph.UpsertApplicationAsync(plan.ApiName, new JsonObject
        {
            ["displayName"] = $"{plan.DisplayName} API",
            ["signInAudience"] = "AzureADMyOrg",
            ["api"] = new JsonObject { ["requestedAccessTokenVersion"] = 2, ["oauth2PermissionScopes"] = scopes },
            ["appRoles"] = roles,
            ["optionalClaims"] = new JsonObject
            {
                ["accessToken"] = new JsonArray(new JsonObject { ["name"] = "email", ["essential"] = false }),
            },
        }, cancellationToken);
        await graph.SendAsync(HttpMethod.Patch, $"applications/{app.ObjectId}",
            new JsonObject { ["identifierUris"] = new JsonArray($"api://{app.AppId}") }, cancellationToken);
        Out.Detail($"{plan.ApiName}: {app.AppId}, scopes {string.Join(", ", ModuleCatalog.Permissions)}, user roles {string.Join(", ", ModuleCatalog.UserRoles)}");
        return app with { ServicePrincipalId = await graph.EnsureServicePrincipalAsync(app.AppId, cancellationToken) };
    }

    public static async Task<App> EnsureClientAsync(
        Graph graph, string uniqueName, string displayName, string redirectUri, App api, IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        var graphPrincipal = await graph.EnsureServicePrincipalAsync(GraphAppId, cancellationToken);
        var app = await graph.UpsertApplicationAsync(uniqueName, new JsonObject
        {
            ["displayName"] = displayName,
            ["signInAudience"] = "AzureADMyOrg",
            ["spa"] = new JsonObject { ["redirectUris"] = new JsonArray(redirectUri) },
            ["requiredResourceAccess"] = new JsonArray(
                new JsonObject
                {
                    ["resourceAppId"] = api.AppId,
                    ["resourceAccess"] = new JsonArray([.. scopes.Select(scope => (JsonNode)new JsonObject
                    {
                        ["id"] = Ids.For(api.UniqueName, "scope", scope),
                        ["type"] = "Scope",
                    })]),
                }),
        }, cancellationToken);
        var principal = await graph.EnsureServicePrincipalAsync(app.AppId, cancellationToken);
        await graph.EnsureAdminConsentAsync(principal, api.ServicePrincipalId!, string.Join(' ', scopes), cancellationToken);
        await graph.EnsureAdminConsentAsync(principal, graphPrincipal, "openid offline_access", cancellationToken);
        Out.Detail($"{uniqueName}: {app.AppId}, redirect {redirectUri}, consented {string.Join(", ", scopes)}");
        return app with { ServicePrincipalId = principal };
    }

    public static async Task EnsureSignUpFlowAsync(Graph graph, Plan plan, IReadOnlyList<string> appIds, CancellationToken cancellationToken)
    {
        var flows = await graph.SendAsync(HttpMethod.Get, "identity/authenticationEventsFlows", null, cancellationToken);
        var flow = flows!["value"]!.AsArray().FirstOrDefault(f => f!["displayName"]!.GetValue<string>() == plan.SignUpFlowName);
        string id;
        if (flow is null)
        {
            var created = await graph.SendAsync(HttpMethod.Post, "identity/authenticationEventsFlows", new JsonObject
            {
                ["@odata.type"] = "#microsoft.graph.externalUsersSelfServiceSignUpEventsFlow",
                ["displayName"] = plan.SignUpFlowName,
                ["onInteractiveAuthFlowStart"] = new JsonObject
                {
                    ["@odata.type"] = "#microsoft.graph.onInteractiveAuthFlowStartExternalUsersSelfServiceSignUp",
                    ["isSignUpAllowed"] = true,
                },
                ["onAuthenticationMethodLoadStart"] = new JsonObject
                {
                    ["@odata.type"] = "#microsoft.graph.onAuthenticationMethodLoadStartExternalUsersSelfServiceSignUp",
                    ["identityProviders"] = new JsonArray(new JsonObject { ["id"] = "EmailPassword-OAUTH" }),
                },
                ["onAttributeCollection"] = new JsonObject
                {
                    ["@odata.type"] = "#microsoft.graph.onAttributeCollectionExternalUsersSelfServiceSignUp",
                    ["attributes"] = new JsonArray(new JsonObject { ["id"] = "email" }, new JsonObject { ["id"] = "displayName" }),
                    ["attributeCollectionPage"] = new JsonObject
                    {
                        ["views"] = new JsonArray(new JsonObject
                        {
                            ["inputs"] = new JsonArray(
                                new JsonObject
                                {
                                    ["attribute"] = "email", ["label"] = "Email Address", ["inputType"] = "text", ["hidden"] = true,
                                    ["editable"] = false, ["writeToDirectory"] = true, ["required"] = true,
                                    ["validationRegEx"] = "^[a-zA-Z0-9.!#$%&’'*+/=?^_`{|}~-]+@[a-zA-Z0-9-]+(?:\\.[a-zA-Z0-9-]+)*$",
                                },
                                new JsonObject
                                {
                                    ["attribute"] = "displayName", ["label"] = "Display Name", ["inputType"] = "text", ["hidden"] = false,
                                    ["editable"] = true, ["writeToDirectory"] = true, ["required"] = true, ["validationRegEx"] = "^.*",
                                }),
                        }),
                    },
                },
            }, cancellationToken);
            id = created!["id"]!.GetValue<string>();
            Out.Detail($"created {plan.SignUpFlowName}");
        }
        else
        {
            id = flow["id"]!.GetValue<string>();
            Out.Detail($"{plan.SignUpFlowName} exists");
        }

        var linked = await graph.SendAsync(HttpMethod.Get, $"identity/authenticationEventsFlows/{id}/conditions/applications/includeApplications", null, cancellationToken);
        var linkedIds = linked!["value"]!.AsArray().Select(a => a!["appId"]!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var appId in appIds.Where(appId => !linkedIds.Contains(appId)))
        {
            await graph.SendAsync(HttpMethod.Post, $"identity/authenticationEventsFlows/{id}/conditions/applications/includeApplications", new JsonObject
            {
                ["@odata.type"] = "#microsoft.graph.authenticationConditionApplication",
                ["appId"] = appId,
            }, cancellationToken);
            Out.Detail($"linked {appId}");
        }
    }
}

static class Users
{
    public static async Task<JsonNode?> FindAsync(Graph graph, string email, CancellationToken cancellationToken)
    {
        var users = await graph.SendAsync(HttpMethod.Get, $"users?$select=id,displayName,mail,identities&$filter=mail eq '{email.Replace("'", "''", StringComparison.Ordinal)}'", null, cancellationToken);
        return users!["value"]!.AsArray().SingleOrDefault();
    }

    public static async Task EnsureAppRoleAsync(Graph graph, JsonNode user, App api, string role, CancellationToken cancellationToken)
    {
        var userId = user["id"]!.GetValue<string>();
        var roleId = Ids.For(api.UniqueName, "role", role);
        var existing = await graph.SendAsync(HttpMethod.Get, $"users/{userId}/appRoleAssignments", null, cancellationToken);
        if (existing!["value"]!.AsArray().Any(a => a!["appRoleId"]!.GetValue<string>() == roleId && a["resourceId"]!.GetValue<string>() == api.ServicePrincipalId))
        {
            return;
        }

        await graph.SendAsync(HttpMethod.Post, $"users/{userId}/appRoleAssignments", new JsonObject
        {
            ["principalId"] = userId,
            ["resourceId"] = api.ServicePrincipalId,
            ["appRoleId"] = roleId,
        }, cancellationToken);
    }

    public static async Task<string> CreateAsync(Graph graph, string domain, string email, string displayName, FileInfo passwordFile, CancellationToken cancellationToken)
    {
        var password = $"{Convert.ToBase64String(RandomNumberGenerator.GetBytes(18))}aA1!";
        var created = await graph.SendAsync(HttpMethod.Post, "users", new JsonObject
        {
            ["displayName"] = displayName,
            ["accountEnabled"] = true,
            ["mail"] = email,
            ["identities"] = new JsonArray(new JsonObject
            {
                ["signInType"] = "emailAddress",
                ["issuer"] = domain,
                ["issuerAssignedId"] = email,
            }),
            ["passwordProfile"] = new JsonObject { ["password"] = password, ["forceChangePasswordNextSignIn"] = false },
            ["passwordPolicies"] = "DisablePasswordExpiration",
        }, cancellationToken);
        await File.WriteAllTextAsync(passwordFile.FullName, password, cancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(passwordFile.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return created!["id"]!.GetValue<string>();
    }
}

static class Teardown
{
    public static async Task EmptyAsync(Graph graph, CancellationToken cancellationToken)
    {
        Out.Step("Emptying the tenant");
        var flows = await graph.SendAsync(HttpMethod.Get, "identity/authenticationEventsFlows", null, cancellationToken);
        foreach (var flow in flows!["value"]!.AsArray())
        {
            await graph.SendAsync(HttpMethod.Delete, $"identity/authenticationEventsFlows/{flow!["id"]}", null, cancellationToken);
            Out.Detail($"deleted user flow {flow["displayName"]}");
        }

        var apps = await graph.SendAsync(HttpMethod.Get, "applications?$select=id,displayName", null, cancellationToken);
        foreach (var app in apps!["value"]!.AsArray())
        {
            await graph.SendAsync(HttpMethod.Delete, $"applications/{app!["id"]}", null, cancellationToken);
            await graph.SendAsync(HttpMethod.Delete, $"directory/deletedItems/{app["id"]}", null, cancellationToken, allowNotFound: true);
            Out.Detail($"deleted app {app["displayName"]}");
        }

        var me = (await graph.SendAsync(HttpMethod.Get, "me?$select=id", null, cancellationToken))!["id"]!.GetValue<string>();
        var users = await graph.SendAsync(HttpMethod.Get, "users?$select=id,displayName", null, cancellationToken);
        foreach (var user in users!["value"]!.AsArray().Where(user => user!["id"]!.GetValue<string>() != me))
        {
            await graph.SendAsync(HttpMethod.Delete, $"users/{user!["id"]}", null, cancellationToken);
            await graph.SendAsync(HttpMethod.Delete, $"directory/deletedItems/{user["id"]}", null, cancellationToken, allowNotFound: true);
            Out.Detail($"deleted user {user["displayName"]}");
        }

        await graph.SendAsync(HttpMethod.Delete, $"servicePrincipals(appId='{Graph.CommandLineToolsAppId}')", null, cancellationToken, allowNotFound: true);
        Out.Detail("deleted the Microsoft Graph Command Line Tools service principal this script's consent created");
    }
}

sealed record App(string ObjectId, string AppId, string UniqueName, string? ServicePrincipalId = null);

static class Ids
{
    public static string For(params string[] parts) =>
        new Guid(MD5.HashData(Encoding.UTF8.GetBytes(string.Join('/', parts)))).ToString();
}

sealed class Graph(HttpClient http) : IDisposable
{
    public const string CommandLineToolsAppId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";

    private static readonly string[] s_scopes =
    [
        "Application.ReadWrite.All", "AppRoleAssignment.ReadWrite.All", "DelegatedPermissionGrant.ReadWrite.All",
        "EventListener.ReadWrite.All", "IdentityUserFlow.ReadWrite.All", "User.ReadWrite.All",
    ];

    public static async Task<Graph> SignInAsync(string tenantId, CancellationToken cancellationToken)
    {
        Out.Step($"Signing in to Microsoft Graph in {tenantId} ({string.Join(", ", s_scopes)})");
        var credential = new DeviceCodeCredential(new DeviceCodeCredentialOptions
        {
            TenantId = tenantId,
            ClientId = CommandLineToolsAppId,
            DeviceCodeCallback = (code, _) =>
            {
                Out.Detail(code.Message);
                return Task.CompletedTask;
            },
        });
        var token = await credential.GetTokenAsync(new TokenRequestContext([.. s_scopes.Select(scope => $"https://graph.microsoft.com/{scope}")]), cancellationToken);
        var http = new HttpClient { BaseAddress = new Uri("https://graph.microsoft.com/v1.0/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return new Graph(http);
    }

    public async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken,
        bool allowNotFound = false, IReadOnlyDictionary<string, string>? headers = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
            {
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            }

            foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            {
                request.Headers.Add(name, value);
            }

            using var response = await http.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
            }

            if (allowNotFound && response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            var replicating = response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest && method != HttpMethod.Get;
            if ((replicating || (int)response.StatusCode is 429 or >= 500) && attempt < 8)
            {
                await Task.Delay(TimeSpan.FromSeconds(5 * attempt), cancellationToken);
                continue;
            }

            throw new InvalidOperationException($"{method} {path}: {(int)response.StatusCode} {text}");
        }
    }

    public async Task<App> UpsertApplicationAsync(string uniqueName, JsonObject properties, CancellationToken cancellationToken)
    {
        var app = await SendAsync(HttpMethod.Patch, $"applications(uniqueName='{uniqueName}')", properties, cancellationToken,
            headers: new Dictionary<string, string> { ["Prefer"] = "create-if-missing" });
        app ??= await SendAsync(HttpMethod.Get, $"applications(uniqueName='{uniqueName}')?$select=id,appId", null, cancellationToken);
        return new App(app!["id"]!.GetValue<string>(), app["appId"]!.GetValue<string>(), uniqueName);
    }

    public async Task<string> EnsureServicePrincipalAsync(string appId, CancellationToken cancellationToken)
    {
        var existing = await SendAsync(HttpMethod.Get, $"servicePrincipals(appId='{appId}')?$select=id", null, cancellationToken, allowNotFound: true);
        existing ??= await SendAsync(HttpMethod.Post, "servicePrincipals", new JsonObject { ["appId"] = appId }, cancellationToken);
        return existing!["id"]!.GetValue<string>();
    }

    public async Task EnsureAdminConsentAsync(string clientPrincipalId, string resourcePrincipalId, string scope, CancellationToken cancellationToken)
    {
        var grants = await SendAsync(HttpMethod.Get,
            $"oauth2PermissionGrants?$filter=clientId eq '{clientPrincipalId}' and resourceId eq '{resourcePrincipalId}' and consentType eq 'AllPrincipals'",
            null, cancellationToken);
        if (grants!["value"]!.AsArray().FirstOrDefault() is { } grant)
        {
            await SendAsync(HttpMethod.Patch, $"oauth2PermissionGrants/{grant["id"]}", new JsonObject { ["scope"] = scope }, cancellationToken);
            return;
        }

        await SendAsync(HttpMethod.Post, "oauth2PermissionGrants", new JsonObject
        {
            ["clientId"] = clientPrincipalId,
            ["consentType"] = "AllPrincipals",
            ["resourceId"] = resourcePrincipalId,
            ["scope"] = scope,
        }, cancellationToken);
    }

    public void Dispose() => http.Dispose();
}

static class Az
{
    public static async Task<string?> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken, bool allowFailure = false)
    {
        var start = new ProcessStartInfo("az") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Couldn't start az.");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode == 0)
        {
            return await output;
        }

        if (allowFailure)
        {
            return null;
        }

        throw new InvalidOperationException($"az {string.Join(' ', arguments.Take(3))} failed: {await error}");
    }
}

static class Paths
{
    public static string Root { get; } = Path.GetFullPath(Path.Combine(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? ".", ".."));
}

static class Out
{
    public static void Step(string text) => Console.WriteLine($"==> {text}");

    public static void Detail(string text) => Console.WriteLine($"    {text}");
}
