# Provision Foundry from the AppHost

The Azure environments provision their own Foundry resource from the AppHost with Aspire's Foundry integration (`Aspire.Hosting.Foundry`), so `aspire deploy` and `scripts/teardown.cs` cover the analysis provider like every other resource. Only a preview of the package exists (`17.0.0-preview.1.26567.5`). It's pinned to that version because `17.0.1-preview` was less than two weeks old when this was written.

Integration behavior and the fixes applied:

| Integration behavior | Experiment |
| --- | --- |
| The typed model catalog lists only `Microsoft-Decision-1` | Deploys `Microsoft-Decision-1.1` version 1, format `Microsoft`, through the string overload |
| Defaults to the `GlobalStandard` SKU | Kept; capacity 100, as in FSG |
| Adds an Agents capability host with a public hosting environment, on a preview API version | Removed from the generated infrastructure; FSG uses no agents |
| Leaves local authentication to its own defaults | `disableLocalAuth: true` and public network access, as in FSG ADR 0007 |
| References add their own default roles | The API identity gets Cognitive Services User through `WithRoleAssignments`, with no reference |

The API reads `SurveyAnalysis:Endpoint` from the account's `AI Foundry API` endpoint output and `SurveyAnalysis:Deployment` = `decision-1-1`. It authenticates with its user-assigned identity through `DefaultAzureCredential`.

When `Parameters:foundry_developer_principal_id` is set at deploy time, that user also gets Cognitive Services User, so a local `aspire run` can call the same deployment with a developer credential. Locally the endpoint comes from the API project's user secrets (`SurveyAnalysis:Endpoint`), never from committed configuration. Local runs provision nothing.

The package brings preview `Azure.AI.Projects` SDKs plus Cosmos DB, Storage and Search hosting packages into the AppHost (about 275 lock-file lines). None of them reach the application hosts.
