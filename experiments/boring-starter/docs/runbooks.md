# Runbooks

One section per alert, plus the operational procedures and the settings people change in Azure. Each alert's
description links to its section here (`docs/runbooks.md#<alert>`). Alerts go to the environment's action group,
`alerts-<env>`: the addresses in the GitHub Environment variable `Parameters__alert_emails` (comma-separated), and in
prod also the webhook in `Parameters__alert_webhook`. Alerts, the action group and the "FakeSurveyGenerator overview" dashboard
(Azure Monitor > Dashboards with Grafana) are deployed with the environment; change them in
`src/Hosts/FakeSurveyGenerator.AppHost/Infrastructure/`, never in the portal.

Useful queries run in the environment's Log Analytics workspace (Application Insights tables: `requests`, `traces`,
`customMetrics`; Container Apps tables: `ContainerAppConsoleLogs_CL`, `ContainerAppSystemLogs_CL`). A caller's or
initiator's object ID is `user_AuthenticatedId` on requests and `customDimensions["enduser.id"]` on log lines.

| Alert | Severity prod / dev |
| --- | --- |
| [Smoke test failed](#smoke-test-failed) | Sev1 / Sev3 |
| [API server errors](#api-server-errors) | Sev2 / Sev3 |
| [API latency](#api-latency) | Sev3 / none |
| [Outbox stuck](#outbox-stuck) | Sev2 / Sev3 |
| [Dead letters](#dead-letters) | Sev2 / Sev3 |
| [Job failed](#job-failed) | Sev2 / Sev3 |
| [Crash loop](#crash-loop) | Sev2 / Sev3 |
| [SQL pressure](#sql-pressure) | Sev3 / none |
| [Ingestion volume](#ingestion-volume) | Sev3 / Sev3 |
| [Runtime setting rejected](#runtime-setting-rejected) | Sev3 / Sev3 |

## Smoke test failed

**Alert:** an execution of the `smoke-test` job failed. It runs every 5 minutes and after each deploy, from inside the
environment: `/health/ready` must answer 200 and a protected endpoint 401 without a token.

**What to do:**
1. Read the execution's log: `ContainerAppConsoleLogs_CL | where ContainerJobName_s == "smoke-test"`. Each check logs
   its path, the status it got and the one it expected.
2. `/health/ready` failing: the API is down or a dependency (SQL, App Configuration) is unhealthy. Check the
   API's replicas and logs, and its latest revision: a bad deploy can be rolled back by activating the previous revision.
3. The 401 check failing with 200: the endpoint lost its authorization. Treat it as a security incident: roll back first.
4. Start the job again once fixed: `az containerapp job start -g <rg> -n smoke-test`.

## API server errors

**Alert:** more than 1% of the API's requests answered 5xx over 5 minutes.

**What to do:**
1. `requests | where cloud_RoleName == "api" and toint(resultCode) >= 500 | summarize count() by name, resultCode`
   shows which endpoints fail; `exceptions` and `traces` with the same `operation_Id` show why.
2. A dependency outage (SQL, Service Bus) shows in `dependencies` with `success == false`.
3. Started with a deploy: roll back to the previous revision, then fix forward.

## API latency

**Alert (prod):** the API's 95th percentile response time was above 1 second over 15 minutes.

**What to do:**
1. `requests | where cloud_RoleName == "api" | summarize percentile(duration, 95) by name` finds the slow endpoints;
   their `dependencies` show where the time goes (usually SQL).
2. SQL pressure at the same time: see [SQL pressure](#sql-pressure).
3. Replicas at their maximum: raise `Parameters__api_max_replicas` and redeploy.

## Outbox stuck

**Alert:** a module's oldest unsent outbox row has waited more than 120 seconds for 5 minutes
(`fakesurveygenerator.outbox.oldest_pending_age`). Integration events aren't reaching Service Bus, so other modules are behind.

**What to do:**
1. Is the Worker running? Its replicas, and `Relaying the <module> outbox failed; retrying in <delay>` warnings in its
   logs. The relay backs off while it fails, doubling up to a minute between attempts.
2. Service Bus unreachable or throttled: the relay's `send <topic>` spans fail. Check the namespace's health and the
   Worker identity's Data Sender role.
3. One row failing again and again (`LastError` on the oldest unsent row in `<module>.OutboxMessages`, by
   `SequenceNumber`). Rows go out in order, so it blocks the module's later events. Oversized payloads and ordering
   keys longer than 128 characters are rejected when written, so look for something else (a namespace setting, a
   property Service Bus refuses). Fix the cause; the relay retries the row.

## Dead letters

**Alert:** a subscription has dead-lettered messages (`DeadletteredMessages` by entity). A consumer gave up on them.
The dead-letter reason says why:
- `poison`: the message can never be handled as it is (unknown subject, unreadable body, or the handler said so).
- `retries-exhausted`: it kept failing through every delayed redelivery (`Messaging:RedeliveryIntervals`, by default
  1, 5 and 15 minutes); the description is the last failure. Something was down or broken for longer than that.
- `MaxDeliveryCountExceeded`: on an ordered (session) subscription, ten failed deliveries; elsewhere, the Worker
  crashed or lost the message's lock repeatedly.

**What to do:**
1. Look without changing anything (Service Bus Explorer in the portal, or the replay job's dry run, below). The
   dead-letter reason says why.
2. Fix the cause (a bug, a missing record, a dependency that was down).
3. Replay: [Dead-letter replay](#dead-letter-replay). A message already handled is completed as a duplicate by the
   consumer's inbox, so replaying is safe. A replayed message gets the whole redelivery schedule again.

## Job failed

**Alert:** an execution of a job other than `smoke-test` failed (non-zero exit, or it ran over its 30-minute limit).
The alert's dimension names the job. Failed executions aren't retried.

**What to do:**
1. `ContainerAppConsoleLogs_CL | where ContainerJobName_s == "<job>"` shows the execution's log; the job logs what it
   did and the exception if it failed.
2. Scheduled jobs (`housekeeping`, `audit-retention`, module jobs) run again on their schedule; start one now with
   `az containerapp job start -g <rg> -n <job>` once the cause is fixed.
3. `migrations` failing stops the deploy; see the deploy workflow's log. The previous revisions keep serving.

## Crash loop

**Alert:** a container app's replicas terminated with a non-zero exit code more than 3 times in 15 minutes.

**What to do:**
1. `ContainerAppSystemLogs_CL | where ContainerAppName_s == "<app>"` shows the restarts;
   `ContainerAppConsoleLogs_CL` the app's last lines before each.
2. Startup failures are usually configuration: an invalid setting fails `ValidateOnStart` and names it.
3. A new revision crashing: activate the previous revision, then fix forward.

## SQL pressure

**Alert (prod):** the database's CPU or log IO stayed above 80% for 15 minutes.

**What to do:**
1. Query Performance Insight in the portal finds the expensive queries; `dependencies` with `type == "SQL"` in
   Application Insights shows which endpoints send them.
2. Missing index: add it in a migration. Sustained load: raise `Parameters__sql_vcores` and redeploy.

## Ingestion volume

**Alert:** the workspace ingested more than `Parameters__ingestion_alert_mb` (dev 800, prod 5000) MB of billable data
in a day. Dev's workspace stops ingesting at its 1 GB daily cap.

**What to do:**
1. `Usage | where IsBillable | summarize sum(Quantity) by DataType` finds the table; for `AppTraces`/`traces`,
   group by `cloud_RoleName` and category.
2. Noisy logs: raise the category's level in the host's `appsettings.json`. Too many traces in prod: the distro's
   rate-limited sampling applies; lower `AzureMonitor:SamplingRatio` only if you set one.

## Erasure request

A person asks to be forgotten. Their Entra object ID (`oid`) appears in the audit trail as `ActorId` or `OnBehalfOfId`
and in telemetry as `enduser.id` (data-handling.md).

1. Find their object ID: `az ad user show --id <upn> --query id -o tsv`.
2. Erase it from every module's audit trail, as the `audit-erase` job (its role may change only the actor columns),
   [started with arguments](#start-a-job-with-arguments):

   ```
   start_job <rg> audit-erase job audit-erase "AuditErase:ActorId=<oid>"
   ```

   The execution's log lists how many values changed per module, never the ID itself. The history of what changed
   stays; who changed it reads `erased`.
3. Telemetry isn't erased: it expires with the workspace's retention (dev 30 days, prod 90 days).
4. Record the request and the execution name where your organisation keeps erasure records.

## Dead-letter replay

Replays one subscription's dead letters to that subscription alone, each as a copy that keeps its original message
ID, so the consumer's inbox handles it at most once. The copy starts the delayed redelivery schedule again.

1. Dry run, which lists what would be replayed, [started with arguments](#start-a-job-with-arguments):

   ```
   start_job <rg> dlq-replay job dlq-replay "DeadLetterReplay:Subscription=<topic>/<subscription>" "DeadLetterReplay:DryRun=true"
   ```

2. Replay: the same without `DryRun`, optionally narrowed with `DeadLetterReplay:Subject=<subject>`,
   `DeadLetterReplay:Since=<ISO 8601 time>` and `DeadLetterReplay:Max=<n>` (default 100). From a terminal, the Worker
   also takes `job dlq-replay --subscription <topic>/<subscription> [--subject] [--since] [--max] [--dry-run]`.

3. The execution's log counts the replays per subject. Messages that don't match stay in the dead-letter queue.

Locally, start `dlq-replay` from the Aspire dashboard after setting `DeadLetterReplay__Subscription` on it.

## Start a job with arguments

`audit-erase` and `dlq-replay` take their arguments per execution. Don't pass `--image`/`--args` to
`az containerapp job start`: that override replaces the job's whole container, so the execution starts without the
job's environment (identity, connection settings) and exits at once. Start the execution with the job's own container
and only the arguments changed. The arguments are `Key=Value`, so nothing reads them as an option. In bash with `jq`
(Azure Cloud Shell has both):

```
start_job() {
  local rg=$1 job=$2; shift 2
  local id container
  id=$(az containerapp job show -g "$rg" -n "$job" --query id -o tsv)
  container=$(az containerapp job show -g "$rg" -n "$job" --query "properties.template.containers[0]" -o json)
  az rest --method post --url "https://management.azure.com$id/start?api-version=2024-03-01" --query name -o tsv \
    --body "$(jq -n --argjson c "$container" '{containers: [$c | .args = $ARGS.positional]}' --args "$@")"
}
```

It prints the execution name. Follow it with
`az containerapp job execution show -g <rg> -n <job> --job-execution-name <name> --query properties.status`.

## Runtime settings

Runtime settings are values people change in App Configuration without a deploy. They are unlabelled key-values under
`Runtime:` in each environment's store, changed by App Configuration Data Owners (dev: the team, from a laptop; prod: the
ops group, from a network connected to the prod VNet). Deployments never write them, and a revision rollback doesn't
roll them back. A missing key means the code default. The App Configuration audit log (`AACAudit` table) records who
changed what.

Deployments grant nobody Data Owner. Someone who can assign roles in the environment's resource group grants it once,
to a group rather than to people:

```
store=$(az appconfig list -g <rg> --query "[0].id" -o tsv)
az role assignment create --assignee-object-id <group-object-id> --assignee-principal-type Group \
  --role "App Configuration Data Owner" --scope "$store"
```

Data-plane access can take up to about 20 minutes to apply. Until then `az appconfig kv` answers `Forbidden`. Use
`--auth-mode login` with every `az appconfig kv` and `az appconfig feature` command.

Every runtime setting is listed here. Add a row with each new `*RuntimeOptions` class.

| Key | Owner | Allowed values | What changing it does |
| --- | --- | --- | --- |
| _None yet_ | | | |

## Runtime setting rejected

**Alert:** `fakesurveygenerator.runtime_settings.rejected` > 0 (Sev3, dev and prod).

**What happened:** someone saved a value under `Runtime:` that fails validation. The app rejected it and keeps
running on the last valid value. The warning log `Runtime setting <section> rejected` names the setting and the
validation errors (never the value).

**What to do:**
1. Find the setting in the warning log, or in the metric's `options.type` dimension.
2. Look up its allowed values in the table above.
3. Correct the value in App Configuration. Within about 30 seconds the app applies it and the rejections stop.

## Deploy dev from a workstation

Until the experiment has CI, `dev` is deployed by a person signed in with the Azure CLI who can create resources and
role assignments in the subscription and app registrations in the tenant. In bash, from the experiment root:

```
export Azure__SubscriptionId=<subscription-id> Azure__TenantId=<tenant-id>
export Azure__Location=southafricanorth Azure__ResourceGroup=rg-fakesurveygenerator-dev
export Parameters__dev_allowed_ips=<your-public-ipv4>/32
export Parameters__alert_emails=<address>
export Parameters__foundry_developer_principal_id=$(az ad signed-in-user show --query id -o tsv)
source external-id.env
dotnet aspire deploy --apphost src/Hosts/FakeSurveyGenerator.AppHost/FakeSurveyGenerator.AppHost.csproj --environment dev
```

`az ad signed-in-user show` must run against the deployment tenant. `dev_allowed_ips` is a comma-separated list of
CIDR ranges allowed through the API's ingress. Nobody else can open the UI or call the API from outside the
environment. The deploy builds the API image with the UI in `wwwroot`, provisions Foundry and the Entra app
registrations, runs the migration job and rolls out the apps.

For local analysis against the same Foundry deployment, put its endpoint in the API's user secrets:

```
dotnet user-secrets --project src/Hosts/FakeSurveyGenerator.Api set SurveyAnalysis:Endpoint https://<foundry>.services.ai.azure.com/
dotnet user-secrets --project src/Hosts/FakeSurveyGenerator.Api set SurveyAnalysis:Deployment decision-1-1
```

## External ID tenant

`dev` users sign in through an Entra External ID tenant of its own (experiment ADRs 0012 and 0015). Set it up before
the deploy that switches sign-in, signed in with the Azure CLI to the subscription's workforce tenant:

```
dotnet scripts/external-id.cs -- setup --subscription <subscription-id> \
  --app-origin https://api.<container-apps-domain> --env-file external-id.env
source external-id.env
```

The first run creates the tenant from `infra/external-id/`, which can take several minutes. Each run prints a device
code for a Microsoft Graph sign-in to the External ID tenant. The first time, a tenant administrator consents to
Microsoft Graph Command Line Tools for the six scopes the script lists. The env file holds the tenant and app IDs as
`Parameters__external_id_*`; with them set, the deploy points the UI, the API docs and the API at External ID and
stops creating the workforce UI and docs registrations. Workforce registrations left over from an earlier deploy aren't
deleted by Bicep: remove them with `az ad app delete` once External ID sign-in works.

To let someone read the audit trail, assign them the auditor role after they have signed up:

```
dotnet scripts/external-id.cs -- assign-auditor --subscription <subscription-id> --email <their address>
```

`create-user` adds an email-and-password user without any role, writing the generated password to the file you name.
Use an address on a real domain or on the tenant's own `<tenant>.onmicrosoft.com` domain: sign-in for a user on the
reserved `example.com` domain fails with `AADSTS5000224`.

To delete the tenant, run `teardown` before `scripts/teardown.cs`. It deletes the user flows, the applications,
every user except the administrator running it and the Graph Command Line Tools service principal, then the tenant
resource and `rg-fakesurveygenerator-dev-identity`:

```
dotnet scripts/external-id.cs -- teardown --subscription <subscription-id>
```

## Cost budget

`dev` has a monthly budget of ZAR 200 on its resource group, emailing at 80% of actual and 100% of forecast spend. The
Budgets API reads `amount` in the subscription's billing currency, ZAR here. The subscription's credit limit is
ZAR 900, so the budget stays well below it.
Budgets are billing guardrails, not part of the application, so the AppHost doesn't own them. Create it once after the
first deploy. `az consumption budget create` can't set notifications, so call the Budgets API directly, with
`startDate` set to the first day of the current month:

```
cat > budget.json <<'JSON'
{ "properties": { "category": "Cost", "amount": 200, "timeGrain": "Monthly",
  "timePeriod": { "startDate": "<yyyy-mm-01>T00:00:00Z", "endDate": "2027-12-31T00:00:00Z" },
  "notifications": {
    "actual80": { "enabled": true, "operator": "GreaterThanOrEqualTo", "threshold": 80, "thresholdType": "Actual", "contactEmails": ["<address>"] },
    "forecast100": { "enabled": true, "operator": "GreaterThanOrEqualTo", "threshold": 100, "thresholdType": "Forecasted", "contactEmails": ["<address>"] } } } }
JSON
az rest --method put --body @budget.json --url "https://management.azure.com/subscriptions/<subscription-id>/resourceGroups/rg-fakesurveygenerator-dev/providers/Microsoft.Consumption/budgets/fakesurveygenerator-dev-monthly?api-version=2023-05-01"
```

Deleting the resource group with `scripts/teardown.cs` deletes the budget too.
