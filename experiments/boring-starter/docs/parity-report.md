# FSG on Boring .NET Starter: milestone 1 parity report

Date: 2026-12-09. Branch `experiment/boring-starter`. Local port only. Nothing was deployed and no Azure resources were created.

## Baseline

| Input | Commit |
| --- | --- |
| Boring .NET Starter | `7ef581b` (PR #8 merge, Azure SQL Database container) |
| FSG behavioral reference | `d7b0be84` (`main` when the branch was cut; `d29f50a` plus dependency bumps, the Azure SQL container change and comment removal) |
| Spike used as evidence | starter `spike/fsg-template-refresh` at `7218997` |

The scaffold was generated from a clean `git archive` of the starter commit, packed into an isolated template hive:

```
dotnet new boring -n FakeSurveyGenerator -o experiments/boring-starter --sample-module false --workflows false --ci none --skip-restore
dotnet new boring-module -n Surveys --allow-scripts yes
```

On 2026-12-11 the scaffold was regenerated from starter `7f2f733` (`32ed9cec`, on top of `4117eb11`) and merged in; see [the retrospective](retrospective.md#refresh-to-starter-7f2f733). It was refreshed again the same day to starter `4b88a69` (`f29b587b`, on top of `32ed9cec`); see [the retrospective](retrospective.md#refresh-to-starter-4b88a69). On 2026-12-16 it moved to starter `ab9762c` (`0c79275c`, on top of `f29b587b`) following the starter's upgrade guide; see [the retrospective](retrospective.md#refresh-to-starter-ab9762c). On 2026-12-17 it moved to starter `5cf612f` (`9e22e9bc`, on top of `0c79275c`), which only bumps Scalar.AspNetCore to 3.5.2 for a security fix. `git diff 9e22e9bc -- experiments/boring-starter` now shows FSG's changes to the current starter output.

`git diff 1db54507 -- experiments/boring-starter` shows every change made after generation. `1db54507` is the plain scaffold commit, `4117eb11` adds the module, and `6e74ff46` removes the starter's comments.

## Verification

Run from `experiments/boring-starter` on an ARM64 workstation with Docker, the .NET 11 SDK, Node.js 24 and Python 3:

```
scripts/verify.sh
```

Result on 2026-12-09 (Docker `aarch64`, the native `linux/arm64` Azure SQL Database container, no emulation):

| Check | Result |
| --- | --- |
| Comment lint (repo-wide) | passed, 5 grandfathered comments |
| `dotnet build` | 0 warnings, 0 errors (warnings are errors) |
| Surveys unit tests (domain, analyzer, resilience, token provider, deadlines) | 90 passed |
| Building-block unit tests | 22 passed |
| Architecture tests | 46 passed |
| Contract tests (OpenAPI and `SurveyCreatedV1` schema snapshots) | 9 passed |
| SQL integration tests | 45 passed |
| System tests (full AppHost: SQL, Service Bus emulator, migrations, API, Worker, jobs, Vite) | 4 passed |
| UI contract drift (`npm run check:api`) | generated types match `openapi/v1.json` |
| UI build | passed |
| React tests (Chromium) | 171 passed (165 ported, 6 new) |
| Browser smoke (real API and SQL, Chromium) | passed; 0 surveys left and exactly 1 `SurveyCreatedV1` outbox row |

`dotnet aspire run` was also checked by hand. With a token from `scripts/dev-token.cs --email`, registration (201), create (201) and list all worked through the API, and through the Vite dev server's `/v1` proxy. The UI flow itself was exercised only by the browser smoke.

The browser smoke serves the production UI build from the API, so it also exercises same-origin hosting. In order, it checks:

- the analysis guards: a read-only token gets 403, 21 options get 400, and a provider failure gets 503;
- registration from token claims (201);
- analysis warnings, including the rigging advisory, and their acknowledgement;
- a create whose response is dropped in the browser after the server accepted it; the UI's retry reuses the idempotency key and gets the replay (`Idempotency-Replayed: true`, same survey, one outbox row);
- the fixed distribution (30 respondents, 20 preferred for Vim, so Vim 20, Emacs 0 and 10 unassigned);
- the detail and list views;
- a second user: an empty list in the UI, "does not exist" for the first user's survey ID, and 404 on a direct delete;
- a stale `If-Match` (412), then the UI delete with the listed ETag (204);
- sign-out.

SystemOne answers come from a deterministic fixture, and every caller uses test JWTs with synthetic profiles.

## Behavior kept

- Integer IDs (SQL HiLo sequences), creation timestamps (`CreatedOn` on users and surveys), and list order newest first.
- Vote generation. The random distribution casts one vote per respondent. The fixed distribution applies preferred votes and leaves the rest unassigned. One-sided puts every vote on one option and stays a domain capability, which the API doesn't expose, as in FSG.
- Limits: 1–1,000,000 respondents, 1–100 options and 250-character text on create; 20 options on analysis. Duplicate options are compared ignoring case and surrounding whitespace, and total preferred votes can't exceed respondents.
- Ownership at the resource level. Detail, list and delete are scoped to the registered owner, and another owner's survey is indistinguishable from a missing one (FSG ADR 0002).
- Registration is idempotent and safe under concurrency (FSG ADR 0003), with the unique subject index deciding the winner.
- The list's winning option, with ties going to the earlier option.
- Analysis keeps the SystemOne request, questions, Decision-1 thresholds and warning texts. The resilience pipeline keeps a 55s attempt, 60s total, no POST retry, 8 concurrent calls and buffered responses, with Entra token caching (FSG ADR 0007). Provider response bodies are no longer logged.
- The UI keeps its forms, results, warning acknowledgement, field-error focus behavior and session-scoped query lifecycle (FSG ADRs 0005 and 0006). Its tests are the FSG suite, adapted.

## Deliberate differences

| Area | FSG | Experiment |
| --- | --- | --- |
| Routes | `/api/survey`, `/api/survey/user`, `/api/survey/analyze`, `/api/user/register` | `/v1/surveys` (POST create, GET list), `/v1/surveys/{id}`, `/v1/surveys/analysis`, `/v1/surveys/registration` |
| Validation failure | 422 with a field dictionary | 400 `ValidationProblem` (starter convention) |
| Domain rule failure | 422 `{ "survey.domain.exception": [message] }` | 422 ProblemDetails with `code` such as `surveys.duplicate-option` |
| Delete another user's survey | 403 | 404, matching detail |
| Create | no idempotency; each POST makes a survey | `Idempotency-Key` required. The UI reuses the key after a failed attempt and rotates it after success or an edit, so "create again" still makes a new survey |
| Delete | unconditional | `If-Match` required (428 without, 412 when stale). List rows carry `eTag`, and detail and create return it as a header |
| Registration profile | OAuth UserInfo lookup | `name` and `email` token claims; the request has no body |
| Identity | Auth0 | `useIdentity()` seam backed by a dev token locally; MSAL with Entra External ID in Azure (milestone 3) |
| Detail response | includes `ownerId`, `ownerExternalUserId`, `createdBy`, `modifiedBy`, `modifiedOn` | drops the owner fields and created/modified-by. The starter's audit trail records actors and changes, with personal data redacted |
| Domain events | best-effort post-save handlers (FSG ADR 0001); a log-only notification | `SurveyCreatedV1` written to the outbox in the same transaction. No subscriber, and the notification is retired |
| Background work | Worker counts surveys every 10 seconds | retired; the starter's Worker runs the outbox relay and platform jobs |
| Detail caching | HybridCache with a Redis L2, ownership checked on cache hits | none yet (remaining-parity milestone) |
| API version badge | API version from `/api/admin/version` | UI version only |
| Survey recalculation | outcome can be recalculated and resets votes | votes are calculated once, in `Survey.Create` (experiment ADR 0003) |

## Template friction found

1. The starter output carries about 40 source comments that FSG's comment lint rejects. EF migration designers now count as generator-owned, and the rest moved to experiment ADR 0001. Every new `dotnet ef migrations add` emits `/// <inheritdoc />` lines that have to be stripped.
2. The lint also counted tool directives (`biome-ignore`, `/// <reference>`), so forking the UI would have grown the baseline, which CI's `--base` check rejects. The lint now skips those two directive forms, and FSG's three directive entries were pruned.
3. The generic authorization matrix assumes that any caller with the right scope or app role gets past authorization, and it fabricates GUID route values. It can't express "registered delegated users only", so it now covers the audit endpoint, and survey authorization has focused tests. The spike found the same.
4. The web defaults (`AllowReadingFromString`) type every integer as `integer | string` in OpenAPI. The API host now sets strict number handling, as FSG does.
5. The idempotency lease was private to `SqlIdempotencyStore`. It is now `IdempotencyEndpoints.Lease`, so the analysis deadline can be pinned against it.
6. Test tokens couldn't carry profile claims (`TestTokens.ForUserWithProfile`, `ApiFactory.CreateUserClientWithProfile`), and `scripts/dev-token.cs` couldn't either (`--email`).
7. Binding the full .NET 11 resilience options type pulls experimental APIs into the configuration generator, so a small options class replaces it.
8. `openapi-typescript` 7.13 requires TypeScript 5, so the generator keeps its own `tools/api-contracts` package.
9. JwtBearer's inbound claim mapping renames `email`. Registration reads both names.

Starter files changed outside the module: `ApiHost.cs` and `Program.cs` (number handling, static files), `IdempotencyEndpoints.cs` and `SqlIdempotencyStore.cs` (the lease), `Compute.cs` and the AppHost project (Vite), `TestTokens.cs` and `ApiFactory.cs`, `scripts/dev-token.cs`, and `AuditAndAuthorizationTests.cs` (matrix scope).

## FSG tests carried over

| FSG suite | Experiment |
| --- | --- |
| Domain `SurveyTests`, `VoteGenerationTests` | MSTest `SurveyTests`, `VoteGenerationTests` and `UserTests`, asserting the same rules through `Survey.Create`. Dropped: guard-clause reflection, `ToString` JSON, recalculation and partial-option states, which have no equivalent with a single factory |
| Validator, edge-case and workload-limit tests | SQL integration tests at the HTTP boundary (400 fields, 422 rules, the limits accepted) |
| Handler tests on EF InMemory (create, detail, delete, users) | real-SQL integration tests: lifecycle, isolation, concurrency, replay, conditional delete, audit and outbox evidence |
| Analyzer, resilience and token-provider tests | ported one for one, plus API-level analysis tests and the deadline pin |
| Cache tests (`GetSurveyDetailQueryTests` cache cases, delete invalidation) | not ported; no cache yet |
| `GetUserQuery`, `IsUserRegisteredQuery` | not ported; endpoints not served |
| Acceptance tests (Playwright .NET) | replaced by the browser smoke |
| React suite (166) | 165 ported. The client-side owner-gating test was retired because the API only returns the caller's surveys. Six tests are new: idempotency key reuse and rotation, ETag and If-Match, 412, and problem mapping |

## FSG ADRs

| FSG ADR | In the experiment |
| --- | --- |
| 0001 Publish domain events after a successful save | Replaced by the starter's transactional outbox |
| 0002 Conceal other users' records | Kept for detail, list and delete. Profile lookup isn't served |
| 0003 Make registration idempotent | Kept, with the profile from token claims (experiment ADR 0004) |
| 0004 Bind identity services to their hosting context | Replaced: `ICurrentActor` from the token; Dapr removed |
| 0005 Scope survey work to the active session | Kept (UI unchanged) |
| 0006 Preserve native validation and dialog focus | Kept (UI unchanged) |
| 0007 Keep analysis provider authentication and resilience explicit | Kept, with resilience settings bound through a small options class (experiment ADR 0005) |
| 0008 Isolate test infrastructure | Replaced by the starter's per-assembly SQL fixture and test AppHost |
| 0009 Package candidates before validation | Not applicable yet (deployment milestone) |
| 0010 Select test reports by type | Not applicable yet (no experiment CI) |
| 0011 Send Container Apps logs through Azure Monitor | Starter observability applies; not verified (deployment milestone) |
| 0012 Match Tailnet links to local ports | Not applicable; no tailnet setup in the experiment |
| 0013 Preserve persistence and serialization boundaries | Replaced: no navigations between aggregates and no entity `ToString` |
| 0014 Keep SQL client packages aligned | Starter package set applies |
| 0015 Keep local deployment credentials out of git | Starter `.gitignore` applies |
| 0016 Leave health endpoints off outside development | Differs: the starter maps anonymous `/health/live` and `/health/ready` in every environment for Container Apps probes |

## Not covered by this milestone

- Azure deployment, the public entry point and packaging the UI into the API image.
- Entra External ID sign-in, trusted registration profiles and ownership continuity for existing accounts.
- Importing existing data. Integer IDs make it possible, but the schema differs: `surveys.Surveys` and friends replace `Survey.Survey`, and `CreatedBy`/`ModifiedBy` columns are gone.
- Live Foundry latency and permissions.
- Redis detail caching, existing `/api` consumers, user lookup and registration status, and the API version footer.

# Milestone 2: isolated Azure dev deployment

Date: 2026-12-10. The `dev` environment runs in its own resource group, `rg-fakesurveygenerator-dev`, in South Africa North, on a separate Visual Studio subscription and Entra tenant from FSG's. It was deployed from an ARM64 workstation with `dotnet aspire deploy --environment dev` (runbook: "Deploy dev from a workstation"). FSG's resources, pipeline and DNS are untouched.

## What runs

| Piece | Choice |
| --- | --- |
| Entry point | The API container app's default `*.azurecontainerapps.io` domain, external ingress restricted to an IP allow list (`dev_allowed_ips`) |
| UI | Copied into the API image's `wwwroot` at publish time (experiment ADR 0011), same origin as the API |
| Sign-in | MSAL against workforce Entra, through a separate UI SPA registration that holds only the survey scopes (experiment ADRs 0007 and 0008) |
| Analysis | Its own Foundry resource with `Microsoft-Decision-1.1` on Global Standard, Entra-only auth, from the AppHost (experiment ADRs 0009 and 0010) |
| Data and messaging | The starter's defaults: serverless Azure SQL behind a private endpoint, Service Bus, App Configuration, Key Vault, Log Analytics, alerts, dashboard and the 5-minute smoke-test job |
| Cache | None (Redis waits for the remaining-parity milestone) |
| Cost guardrail | ZAR 200 monthly budget on the resource group (runbook: "Cost budget") |

The first successful deploy ran 99 steps in 10m 7s, of which provisioning SQL took 3m 22s and building the API image 2m 16s. A redeploy with UI and Entra changes took 3m 43s. After it reported success, the old revision kept answering for a few minutes until it finished deprovisioning, so a post-deploy check can briefly see the previous UI.

## Verification in Azure

| Check | Result |
| --- | --- |
| `aspire deploy` | Succeeded on the second attempt; the first failed before touching Azure on an invalid parameter name |
| Migration job, smoke-test job | Succeeded; the smoke test passes every 5 minutes |
| Anonymous probes | `/health/ready` 200 (23s on a cold start, since the API scales to zero), `/` 200 with the UI, `/client-config.json` in MSAL mode, `/v1/surveys` 401 |
| Browser walkthrough (your account) | MSAL sign-in, registration 201, live analysis with three warnings including the rigging advisory, acknowledgement, create, detail (Vim 20, Emacs 0, 10 unassigned), My Surveys with the winning option, conditional delete from the list |
| Second user (`fsg-experiment-user2`) | Empty list; "does not exist" for the first user's survey; `GET` and `DELETE` of that survey return 404 `survey.not-found`; sign-out through Entra's logout endpoint |
| `scripts/check-deployed.py` with a delegated token | Registration from claims, 10 live analyses, create, idempotent replay (`Idempotency-Replayed: true`, same survey), list, stale `If-Match` 412, conditional delete 204, then 404 |
| `SurveyCreatedV1` on Service Bus | One `send surveys` span from the Worker's outbox relay, linked to the original create request; the replayed create sent nothing |
| Live analysis latency | API-side Foundry calls (10): p50 223 ms, max 1.55 s. End-to-end through the API: p50 0.29 s, max 3.13 s, where the first call included a 1.25 s managed-identity token fetch. The 55 s attempt timeout and 58 s endpoint deadline leave ample headroom |

Decision-1.1 returned the same response shape as Decision-1, and the ported thresholds produced the expected warnings for the rigged editor survey. Nothing was retuned.

## Template friction found

1. The UI's build-only image is built for the target platform (`linux/amd64`) like any other image. On an ARM64 workstation without emulation the generated Node build stage can't run, and Aspire's layering build can't consume an arm64 UI image. Running the build stage on `$BUILDPLATFORM` and adding a `scratch` stage fixed it (experiment ADR 0011). Both changes go through Aspire's generated-Dockerfile hooks, and the extra stage only exists in publish mode.
2. Workforce access tokens carry no `email` without an optional claim on the API registration (experiment ADR 0008).
3. `entra-preauth.bicep` pre-authorizes a client for every API scope. Entra then puts every pre-authorized scope in the token, so the UI's tokens carried `Surveys.Audit.Read` until the UI was limited to the survey scopes.
4. The starter's rule that every endpoint declares a permission has no place for a public, browser-bootstrap file. `/client-config.json` sits outside `/v1` with a named exemption (experiment ADR 0007).
5. Aspire's Foundry integration is preview-only. It adds an Agents capability host by default, its model catalog lacks Decision-1.1, and it brings about 275 lock-file lines of unrelated packages into the AppHost (experiment ADR 0009).
6. Aspire parameter names allow only letters, digits and hyphens, so a `Parameters:snake_case` setting needs `AddParameterFromConfiguration`. This only surfaced at deploy time, because `aspire publish` without the setting skips the parameter.
7. `aspire do --list-steps` fails on the starter's custom migration step, which depends on a step registered by lifecycle callbacks that listing doesn't run.
8. The workstation's global `aspire` CLI (13.6.1) is older than the repository's pinned tool (17.0.0). Scripts and docs now use `dotnet aspire`.
9. `bootstrap.cs` didn't know the name of the Cognitive Services User role and printed its GUID.
10. The containerised UI build had no `VITE_APP_VERSION`, so the title showed the placeholder. The Vite config now falls back to `package.json`'s version.
11. A workstation deploy needs one resource provider registered by hand (`Microsoft.Dashboard`). `bootstrap.cs` would have done it.
12. New tenant members must register MFA under security defaults before they can sign in, and the registration page fails in an incognito profile.

## What CI would need

`scripts/bootstrap.cs --what-if` for `dev` plans: the 15 resource providers, a deploy identity `id-fakesurveygenerator-dev-deploy` with a federated credential for the CI system's OIDC subject, Contributor plus Role Based Access Control Administrator limited to the 8 roles the AppHost grants (now including Cognitive Services User), Microsoft Graph `Application.ReadWrite.OwnedBy` granted by an admin, and the deploy variables `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` and `Azure__*`. The alert address, allow list and Foundry developer principal would become environment variables.

## Not covered by this milestone

- Observed daily cost: Cost Management had no data on the day of the deploy. Read it from Cost Management > Cost analysis for `rg-fakesurveygenerator-dev` after a full day.
- Public hosting, a custom domain and Entra External ID (next milestone).
- CI deploys, data import, Redis and the remaining parity items.

# Milestone 3: Entra External ID sign-in

Date: 2026-12-10. People sign in to `dev` through a Microsoft Entra External ID tenant of its own, `fsgexpdev<hash>.onmicrosoft.com`, with email and password. External ID is the candidate replacement for FSG's Auth0. Google sign-in, FSG's other Auth0 connection, is left to a later milestone, and so is moving Auth0 users (experiment ADR 0016 records the intended approach). FSG still signs in with Auth0.

## What changed

| Piece | Choice |
| --- | --- |
| Tenant | Created from `infra/external-id/` (adapted from FSG draft PR #2879) in `rg-fakesurveygenerator-dev-identity`, country `ZA` in the `Europe` geography, linked to the subscription for billing. Creating it asked for no billing change (experiment ADR 0012) |
| Tenant configuration | `scripts/external-id.cs`: API, UI and docs registrations, tenant-wide admin consent, an email-and-password sign-up flow that collects a display name, the auditor role, test users and teardown, all through Microsoft Graph (experiment ADR 0015) |
| UI and API docs | Same MSAL code and Scalar setup, pointed at External ID by runtime config. The workforce UI and docs registrations are deleted |
| API | Two JWT schemes chosen by issuer: External ID tokens must be delegated, workforce tokens must be app-only, so the smoke job keeps its managed identity (experiment ADR 0013) |
| Audit trail | Delegated callers need `Surveys.Audit.Read` and the assigned `Surveys.Auditor` role; services keep the `Surveys.Audit.Read.All` app role (experiment ADR 0014) |

## Verification in Azure

| Check | Result |
| --- | --- |
| Tenant creation | `what-if` accepted `ZA`/`Europe`; created in a few minutes |
| Setup script and redeploy | Setup created the three registrations, consent and the sign-up flow; `aspire deploy` succeeded and `/client-config.json` returned the External ID authority |
| Self-service sign-up | You signed up with an email alias, one-time code, password and display name; registration returned 201 from the token's `name` and `email` |
| Your UI token | External ID issuer, audience the API, `Surveys.Read Surveys.Write`, the `Surveys.Auditor` role, `email` and `name` |
| `scripts/check-deployed.py` with your External ID token | Registration from claims, 10 live analyses (p50 0.32 s, max 2.38 s), create, idempotent replay, list, stale `If-Match` 412, conditional delete 204, then 404 |
| Browser walkthrough (you) | Analysis with three warnings, acknowledgement, create (Vim 20, Emacs 0 of 30), detail, My Surveys, delete from the list, sign-out |
| Second user (password account created by the script) | Empty list; "does not exist" for your survey; `GET` and `DELETE` of it return 404 `survey.not-found`; sign-out |
| Audit trail through the docs client | You: 200 with entries. Second user: the docs token carries `Surveys.Audit.Read` from tenant-wide consent but no role, and gets 403. The UI token gets 403 |
| Scalar | The OpenAPI document's OAuth flow uses the External ID authorize and token endpoints and the three API scopes |
| Smoke-test job | Succeeds every 5 minutes after the switch, on its workforce app-only token |
| Local checks | `scripts/verify.sh` passes, including `IssuerSplitTests` and the auditor rule in the authorization matrix (53 SQL integration tests) |

## Template friction found

1. The starter trusts one Entra tenant for every caller. Customer sign-in in an External ID tenant plus managed-identity callers in the workforce tenant needed a second, issuer-routed JWT scheme in `ApiPlatform` (experiment ADR 0013).
2. Admin consent in External ID is tenant-wide, so a delegated scope can't by itself limit who reads the audit trail. `RequirePermission` gained an optional user role (experiment ADR 0014).
3. Adding the role check as a separate authorization policy made the endpoint stop enforcing the starter's scope-or-app-role rule: anonymous requests reached the audit trail. The authorization matrix caught it before deployment. The policy now checks authentication, scope and role itself.
4. The AppHost's Graph Bicep can't reach a second tenant. A tenant-scope deployment there needs Owner at the root, and Graph Bicep can't create user flows, so a script configures the tenant (experiment ADR 0015).
5. The Azure CLI's Microsoft Graph token lacks the user-flow and identity-provider permissions. The script asks for its own device-code token, which means one sign-in per run.
6. A password user created with an address on the reserved `example.com` domain couldn't sign in (`AADSTS5000224`, `NotAllowedTenantBlockedTenantFraud`). The same kind of user on the tenant's own `onmicrosoft.com` domain signs in normally.
7. In the embedded preview browser, External ID's sign-in page sometimes reported "issue looking up your account" while the server confirmed the account existed, and the first sign-up attempt failed with `AADSTS90100`. Retrying got through each time. Neither failure appeared in the tenant's sign-in log.
8. Deleting the tenant failed with `ActiveServicePrincipal` until the Microsoft Graph Command Line Tools service principal, created by the setup script's consent, was deleted. The built-in Microsoft service principals don't block it. `teardown` now deletes it (experiment ADR 0015).

## Teardown

On the same day, after the checks passed: `scripts/external-id.cs teardown` emptied the tenant. Its tenant deletion first failed on friction item 8; with that service principal removed, the tenant and `rg-fakesurveygenerator-dev-identity` were deleted. `scripts/teardown.cs` then deleted the container apps and jobs, the Container Apps environment, the workforce API registration and `rg-fakesurveygenerator-dev` with its budget, and purged the Key Vault. The workforce UI and docs registrations and the workforce test user were deleted earlier, once External ID sign-in worked. The subscription now holds only the resource groups it had before the experiment.

## Not covered by this milestone

- Google sign-in (a later milestone) and linking existing Auth0 users (the data-import milestone, experiment ADR 0016).
- Observed daily cost: Cost Management was still rate-limited and lagging on teardown day. Cost history remains readable in Cost analysis for both resource groups afterwards.
- MFA, custom branding and a custom domain.
