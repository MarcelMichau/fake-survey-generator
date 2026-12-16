# Retrospective: FSG on Boring .NET Starter

Date: 2026-12-10, after three milestones: the local port, an isolated Azure `dev` deployment, and Entra External ID sign-in. The evidence is in [the parity report](parity-report.md) and [the experiment's ADRs](adr). This document draws the conclusions.

## Verdict

FSG is better off on the starter in almost every way that matters for keeping a service correct and operable: module boundaries that tests enforce, a stricter and more honest HTTP contract, a transactional outbox, real-SQL and browser testing, and one AppHost that describes local and Azure environments together. The price is owning a much larger codebase than FSG has today, about 5,800 lines of starter platform code next to an 1,800-line Surveys module, plus a migration of routes, data and identity that existing users and consumers would notice.

The template's friction was concentrated rather than spread out. Of the 29 friction items recorded, the biggest group came from one assumption: that every caller comes from a single workforce Entra tenant. FSG's real identity situation, customers in a customer directory and services in a workforce tenant, meant changing the starter's platform code rather than only filling in a module. Most of the other items were small defaults or tooling edges, each fixed in under an hour.

## Where the template caused friction

| Theme | Items | What happened |
| --- | --- | --- |
| Single-tenant identity | M1 6, 9; M2 2, 3; M3 1, 2, 3, 4, 5 | No email in workforce access tokens; pre-authorization handing every scope to every client; no way to accept customer tokens alongside managed identities; no per-user role on top of a scope; the AppHost's Graph Bicep unable to reach a second tenant. External ID took a second JWT scheme, a role rule and a 560-line setup script (experiment ADRs 0008, 0013–0015) |
| Comment conventions | M1 1, 2 | The starter explains itself in about 40 source comments, which FSG's comment ban rejects. They moved to experiment ADR 0001, and every `dotnet ef migrations add` still emits `<inheritdoc />` lines to strip |
| Generic test helpers | M1 3, 6; M3 3 | The authorization matrix assumes scope or app role is the whole story, so it couldn't express "registered users only" or a required user role. Test tokens and `dev-token.cs` couldn't carry profile claims |
| Defaults that leaked | M1 4, 5, 7; M2 4, 10 | Lenient number handling typed every integer as `integer \| string` in OpenAPI; the idempotency lease was private; binding .NET 11's resilience options pulled experimental APIs into the configuration generator; the rule that every endpoint declares a permission had no place for a public browser-bootstrap file; the UI image had no version |
| Aspire and tooling edges | M1 8; M2 1, 5, 6, 7, 8, 9, 11 | The UI build stage couldn't run on an ARM64 workstation; the Foundry integration is preview-only and drags in unrelated packages; the OpenAPI type generator needs its own TypeScript 5 package; parameter names can't contain underscores, which only fails at deploy time; `aspire do --list-steps` breaks on the custom migration step; `bootstrap.cs` didn't know a role name or register one provider |
| Platform behaviour outside the template | M2 12; M3 6, 7, 8 | MFA registration in incognito, `example.com` users blocked as fraud, a flaky sign-in page in an embedded browser, and a tenant that can't be deleted while a consent service principal exists |

The serious one wasn't any single item. It was M3 item 3: adding a role check as a separate authorization policy silently stopped the endpoint enforcing its scope rule, so anonymous requests reached the audit trail. The authorization matrix caught it, which says something good about the template's tests. It also says that the starter's `RequirePermission` is easy to extend in a way that breaks it.

## What the template could improve

In rough order of value to a project like FSG:

1. **Make the identity model a template choice, not an assumption.** Offer "workforce only" (today's behaviour) and "customer directory plus workforce services" as options. The second would generate the issuer-routed schemes from experiment ADR 0013, keep app-only tokens on the workforce side, and ship the External ID setup and teardown script. This one change would have removed the largest group of friction items.
2. **Let permissions carry a user role.** `RequirePermission(permission, userRole)` from experiment ADR 0014 belongs in the starter, with the policy written so it enforces scope, role and authentication itself. Tenant-wide admin consent makes this necessary for any audit or admin endpoint in a customer directory.
3. **Pre-authorize clients per scope set.** `entra-preauth.bicep` should take the scopes for each client instead of granting every scope to every client, since Entra puts every pre-authorized scope in the token.
4. **Teach the authorization matrix about endpoint metadata.** It should read required user roles and registration requirements from metadata, rather than assuming any caller with the scope passes. The experiment's version already handles user roles.
5. **Ship a hosting story for a browser UI.** The runtime `/client-config.json` (experiment ADR 0007), copying the UI build into the API image (ADR 0011), the `$BUILDPLATFORM` build stage for ARM64 workstations and the version fallback are generic. Every starter project with a SPA will need them.
6. **Fix small defaults.** Strict number handling, a public idempotency lease, test tokens with arbitrary claims, `--claim` on `dev-token.cs`, an options class instead of binding experimental resilience types, hyphenated Aspire parameter names in examples, and complete role names and providers in `bootstrap.cs`.
7. **Keep the starter's rationale out of source.** A generated `docs/adr` set instead of explanatory comments would suit projects with FSG's comment rule, and arguably every project, since comments rot faster than decisions do.

## Refresh to starter `7f2f733`

Date: 2026-12-11. The starter took the improvements above that it could take as source (MarcelMichau/boring-dotnet-starter#9: phases 7d, 7e and 7f), and the experiment was brought up to date with them.

### How the refresh went without an upgrade script

1. Packed `Boring.Templates` from the original commit (`7ef581b`) and the new one (`7f2f733`), each into its own template hive, and generated both with the original switches: `dotnet new boring -n FakeSurveyGenerator --sample-module false --workflows false --ci none`, then `boring-module -n Surveys`.
2. Checked the method: the old output matched the scaffold commit `4117eb11` apart from that commit's manual steps (the `ModuleCatalog` entry, the accepted OpenAPI snapshot and lock files) and freshly random `UserSecretsId`s.
3. Committed the new output on top of `4117eb11` (`32ed9cec`), with those manual steps replayed and the old `UserSecretsId`s, lock files and OpenAPI snapshot kept. Then merged it into the experiment branch, so git's merge base is the old scaffold and only the template's changes arrive.

46 changed files merged cleanly and 16 conflicted. Every conflict was in a file FSG had edited for an item the starter now covers, which is what you would expect. Reintroduced source comments were nearly a non-issue: where FSG had deleted a comment and the template didn't touch that line, the merge kept the deletion. Only two comments came back, both inside conflict hunks.

Three things went wrong, and an upgrade script would need to handle each:

- **Schema changes arrive as edits to the initial migration.** The starter now orders the outbox by a sequence (`OutboxSequence`, `SequenceNumber` primary key) and made that change by editing the module template's first migration in place. The edit merged *cleanly* into FSG's own `InitialSurveys` migration, which a real database has already applied, and integration tests then failed with "There is already an object named 'surveys.OutboxSequence'". The fix was to keep FSG's migrations and add `OutboxSequence`. The scaffolded migration added the new key column with default `0`, which fails as soon as two unsent rows exist, so it now backfills from the sequence. An upgrade script must treat migration files as never-merge, and the starter should ship building-block schema changes with release notes rather than migration edits.
- **A building-block API changed under module code.** `Outbox.Add` became `Outbox.AddAsync`, so FSG's publisher stopped compiling. A one-line fix, but a package bump would show the same break.
- **Generation isn't reproducible from `.boring.json` alone.** The file records the template version and switches. It doesn't record the `boring-module` runs, the manual steps after generation, or the `UserSecretsId`s, and the packed template leaves out lock files that the folder install included. Each of these had to be dealt with by hand before the diff was clean.

The merge approach itself worked, and it leaves the regenerated scaffold commit as the next refresh's merge base. That is direct evidence for building the `upgrade` script on the cruft/copier model. The script should record module generations in `.boring.json`, keep existing `UserSecretsId`s, exclude migrations and lock files from the merge, and print the starter's breaking changes.

After the fixes, `scripts/verify.sh` passed in full: comment lint, build, 92 Surveys unit, 57 building-block, 54 architecture, 11 contract, 52 SQL integration and 4 system tests, the UI contract check, 176 UI tests, the browser smoke and the API image. Nothing was deployed: the `dev` environment stays torn down.

### What FSG could delete

| Before the refresh | After |
| --- | --- |
| 29 starter files edited, +207/−55 lines | 19 files, +63/−40, most of them comment removals |
| Issuer split inside `ApiPlatform.AddAuthentication` | `CustomerIdentity.cs` in the Api host (63 lines), passed to `AddApiPlatform(...)` |
| Role-aware policy in FSG's edited `Permissions.cs` | The starter's `RequirePermission(SurveysPermissions.AuditRead, SurveysRoles.Auditor)` |
| `SurveysPermissions.Auditor`, `IModule.UserRoles`, `ModuleCatalog.UserRoles` added by FSG | `SurveysRoles` and the starter's user roles, which the architecture rules and `entra.bicep` now use |
| `ForUserWithProfile`, `ForUserWithRoles`, `CreateUserClientWithProfile`, `CreateUserClientWithRoles` | `TestCaller.User(...) with { Claims = [...] }` or `{ UserRoles = [...] }` |
| `dev-token.cs --email` | `--claim name=... --claim email=...` |
| Docs authority, public idempotency lease and strict numbers as FSG edits | The starter's own (FSG's lease edit merged as identical) |

FSG had already switched to strict number handling, so the OpenAPI document and the generated TypeScript types didn't lose any `| string` variants. The only OpenAPI change is a description on the audit endpoint saying delegated callers need the auditor role.

### Friction that remains

- **Identity model (expected).** `Entra:Environments:<env>:PreAuthorizedClients` takes fixed app IDs from `appsettings.json`, but FSG's workforce UI client is registered in the same deployment, so its ID is only a Bicep output. `entra-preauth.bicep` therefore keeps an FSG `uiClientId` parameter. `entra.bicep` keeps the UI app and the `email` optional claim, `Identity.cs` keeps its `workforceSignIn` switch, and `TestTokens` keeps a customer issuer because `TestTokens.Create` always signs as the one test issuer.
- **UI hosting (expected).** The endpoint rule still needs FSG's `/client-config.json` exemption.
- **New: the authorization matrix and route constraints.** `AuthorizationMatrix.PathFor` filled every route parameter with a GUID. FSG's `/{id:int}` routes then answered 404 before authorization ran, and the starter's new `AuthorizationPolicyTests` failed. FSG now fills a parameter with a value its constraint accepts. The starter should take that fix.
- **New: endpoints only users may call.** With the `arrangeAuthorizedCaller` hook registering users, the matrix passes every user case on every survey endpoint. It still can't cover them, though, because `RequirePermission` always admits the `.All` app role, and FSG's handlers then refuse services with `403 surveys.user-required`. The matrix can't tell that domain 403 from an authorization 403, and the write endpoints passed only because validation fails before the user check. The matrix stays on the audit endpoint until the starter can declare an endpoint delegated-only.
- **Minor.** The generated README's examples use the `Orders` sample module even when it was generated with `--sample-module false`.

## Refresh to starter `4b88a69`

The starter answered the 7f2f733 findings in #15, #16 and #17: the matrix fills route parameters from their constraints, `RequirePermission(..., delegatedOnly: true)` refuses services, and the template now ships `CHANGELOG.md` and a `.boring-module.json` for each module.

### How the refresh went

The same steps as before ran with `32ed9cec` as the merge base. Because the regenerated scaffold commit from the last refresh holds the manual steps already, the new scaffold commit (`f29b587b`) only had to apply the difference between the 7f2f733 and 4b88a69 generations, leaving out the regenerated `UserSecretsId`s. The template diff was 11 files. One conflicted: `AuthorizationMatrix.cs`, where FSG's own `PathFor` fix met the starter's and the starter's version was taken. No migration changed.

The CHANGELOG made the refresh a checklist rather than detective work. Its one **Breaking** entry for this range (`PathFor(endpoint, services)`) arrived with the merge, since FSG's only caller is the starter's own test. The rest were features to adopt.

One thing failed: `.boring-module.json` in `templates/module` carries `//#if (withExample)` template conditionals, which FSG's comment lint counted as new comments. The engine strips them at generation (the generated `src/Modules/Surveys/.boring-module.json` has none), so the lint now treats `//#if`, `//#else` and `//#endif` as directives, like `biome-ignore`.

`scripts/verify.sh` then passed in full: comment lint, build, 92 Surveys unit, 57 building-block, 73 architecture (19 of them new from the starter), 11 contract, 51 SQL integration and 4 system tests, the UI contract check, 176 UI tests, the browser smoke and the API image. Nothing was deployed.

### What FSG could delete

| Before the refresh | After |
| --- | --- |
| 20 starter files edited, +75/−41 (the 7f2f733 figure above was taken before FSG's `PathFor` fix) | 19 files, +63/−40: `AuthorizationMatrix.cs` is the starter's again |
| `RegisteredUsers.UserRequired()`, `IsUser`, and the service checks in `RegisterUserHandler` and the analysis endpoint (`403 surveys.user-required`) | `delegatedOnly: true` on the six user endpoints; the policy refuses services before the handler runs |
| Three integration tests asserting `surveys.user-required` for services | The matrix, now over every `/surveys` endpoint with a registration hook, checks service refusal on each one |
| Matrix limited to `/surveys/audit` | Matrix over all of `/surveys` |

On the six user endpoints, the OpenAPI document now lists only the delegated scope and adds a "Users only" description. The regenerated TypeScript client gains only those descriptions as doc comments; no type changed.

### Friction that remains

- **Identity model (expected).** Unchanged: `PreAuthorizedClients` still takes fixed app IDs, so `entra-preauth.bicep` keeps FSG's `uiClientId`; `entra.bicep`, `Identity.cs` and `TestTokens` keep their FSG additions.
- **UI hosting (expected).** The `/client-config.json` exemption stays.
- **Comment-lint directives.** Any template file that uses `//#if` conditionals now passes FSG's lint, but a template using `<!--#if -->` or `##if` would fail again. Only the `//` form appears in the starter today.

## Refresh to starter `ab9762c`

32 starter commits since `4b88a69`: external HTTP services with job-scoped Key Vault access, NuGet auditing, shared `ModuleApiFixture`, .NET file-based scripts with `scripts/shared/`, `EntraRegistrations` removed, `AddOptionsWithValidateOnStart`, a Scalar link in the dashboard, and the documentation site. The starter now ships an upgrade guide (`docs/guides/upgrade.md`).

### How the refresh went

The upgrade guide describes the method this experiment had been using: generate old and new output from the recorded `.boring.json` and `.boring-module.json` inputs, carry over existing `UserSecretsId`s, leave out lock files, apply the diff, then build and test. Following it, the scaffold commit (`0c79275c`, on `f29b587b`) applied 75 files. The Api and AppHost kept their secret-store IDs, and ServiceDefaults got a fresh one because it is a new store.

The merge conflicted in five files:

- `SmokeTest.cs` and `ConfigurationRuleTests.cs`: FSG had only removed comments, so the starter's version was taken and the comments removed again.
- `Identity.cs` and `Compute.cs`: `AddIdentity` now returns the Entra Bicep resource directly. FSG's `workforceSignIn` switch, `uiClientId`, UI resource and External ID branch were kept, reading outputs from `entra` instead of `registration.Entra`, and `AddJobs` now takes the external references.
- `SurveysModule.cs`: FSG's publication with the new `SurveysTopic.Name`, which is `surveys` as before, so the deployed topic doesn't change.

Two breaks surfaced only at build time: FSG's `SurveysApi` exposed `SqlSettings` from a field the shared `ModuleApiFixture` replaced (now `s_fixture.Sql.Settings`), and adopting `ConfigureStandardBudget` dropped a `using` the retry extension still needed.

The **Breaking** CHANGELOG entries were all checked against FSG:

- **Implicit vault grants removed.** No effect: FSG's app code never reads Key Vault, and the analysis client reaches Foundry with the API's managed identity, so nothing is declared with `RequiresSecrets`.
- **`EntraRegistrations` removed.** Handled in the `Identity.cs` and `Compute.cs` conflicts.
- **NuGet auditing.** Restore passed with no advisories; lock files were refreshed.

The generated README's first-run text assumes a solution without modules (a placeholder `Example.Read` scope), so FSG's copy now mints a token with the Surveys scopes.

`scripts/verify.sh` passed in full: comment lint, build, 92 Surveys unit, 75 building-block, 79 architecture, 11 contract, 51 SQL integration and 4 system tests, the UI contract check, 176 UI tests, the browser smoke and the API image. The OpenAPI document and event schemas didn't change. Nothing was deployed.

### What FSG could delete or simplify

| Before the refresh | After |
| --- | --- |
| A hand-written assembly fixture in `SurveysApi.cs` (SQL container, API factory, migrations, metric recorder) | The starter's `ModuleApiFixture` |
| `RemoveAllResilienceHandlers().AddStandardResilienceHandler().Configure(...)` under `#pragma warning disable EXTEXP0001` for the analysis client | `ConfigureStandardBudget((services, options) => ...)`, with the same named options, so FSG's resilience tests pass unchanged |
| `AddOptions().ValidateOnStart()` plus a separate validator registration for analysis and client identity options | `AddOptionsWithValidateOnStart<TOptions, TValidator>()` |
| `Out` and `Paths` copied into `scripts/external-id.cs` | `#:include shared/Out.cs` and `shared/Repository.cs` |
| FSG's comment lint treating `//#if` as a directive | Reverted: the starter's `.boring-module.json` no longer uses conditionals |
| 19 starter files edited, +63/−40 | 19 files, +63/−35 |

### Friction that remains

- **Identity model (expected).** Unchanged: `entra-preauth.bicep` keeps FSG's `uiClientId`, and `entra.bicep`, `Identity.cs` and `TestTokens` keep their FSG additions. Removing `EntraRegistrations` made `Identity.cs` and `Compute.cs` conflict again, because they are the files FSG customises most.
- **UI hosting (expected).** The `/client-config.json` exemption stays, and `Compute.cs` keeps the Vite UI resource.
- **README written for an empty solution.** The no-sample README's first-run instructions name a placeholder scope; any project that has added modules has to edit them.
- **Foundry isn't an external HTTP service.** The new `ExternalServices` declaration and `ExternalReferences` fit third-party APIs with keys in Key Vault. FSG's analysis client calls an Azure resource with a managed identity, which the AppHost still wires by hand.

## Better or worse off

| Area | FSG today | On the starter | Net |
| --- | --- | --- | --- |
| Structure | `Api`, `Application`, `Worker`; one 2,864-line `Application` project holding domain, features and infrastructure | Hosts, building blocks and a Surveys module of vertical slices behind a contracts project; boundaries checked by 46 architecture tests | Better, at the cost of 12 production projects instead of 5 |
| Code owned | 3,985 lines of production C# | 7,580, of which 5,762 are starter platform and hosts | Worse in volume: the platform becomes FSG's to maintain. Later starter fixes can flow in by regenerating and merging (see the refresh above), though not yet with a script |
| HTTP contract | `/api/...`, 422 for validation and domain failures, no idempotency, unconditional deletes, 403 when deleting another user's survey | Versioned `/v1`, ProblemDetails with codes, required idempotency keys, `If-Match` deletes, 404 concealment | Better, but a breaking change for any existing consumer |
| Domain and events | Recalculable surveys; best-effort post-save events (FSG ADR 0001) | One factory, votes fixed at creation; `SurveyCreatedV1` in a transactional outbox | Better reliability; recalculation is gone (experiment ADR 0003) |
| Dependencies | Dapr, Redis, Auth0, Duende IdentityModel, FluentValidation, CSharpFunctionalExtensions, Dapper | The starter's set: Microsoft.Identity.Web, built-in validation, discriminated unions | Better: fewer third-party libraries and no Dapr sidecar |
| Testing | EF InMemory handler tests, Playwright acceptance tests | Real-SQL integration, contract snapshots, a full-AppHost system test, a browser smoke against the real API, and an authorization matrix, all in `scripts/verify.sh` | Clearly better; the matrix and the browser smoke both caught real bugs |
| Infrastructure | Hand-written Bicep, azd and an Azure DevOps pipeline that works today | One AppHost generating Bicep for `dev` and `prod`, with alerts, a dashboard, platform jobs, a smoke job and teardown scripts | Better coherence and operations, but no CI yet, and a preview Foundry integration |
| Identity | Auth0 with email and Google; profile from UserInfo | Entra; profile from token claims; External ID proven for email and password | Even: Entra fits the platform, but External ID needed starter changes, and Google and user migration are unproven |
| Conventions | No source comments, ADRs, glossary | Starter conventions plus FSG's, with the comment ban winning | Compatible after the ADR 0001 move and the lint's directive rule |
| Not yet at parity | Redis detail cache, user lookup and registration status, API version footer, tailnet setup | Missing | Remaining-parity milestone |

## Decision factors still open

- **CI deploys.** FSG's pipeline works today. The starter's GitHub-oriented bootstrap is planned (`bootstrap.cs --what-if`) but untested, and FSG uses Azure DevOps.
- **Moving data and users.** Integer IDs make an import possible, but the schema differs, and Auth0 users need linking by verified email (experiment ADR 0016).
- **Google sign-in** in External ID.
- **Cost.** The `dev` environment's daily cost was never measured before teardown. Cost analysis still holds the history.
- **Owning the platform.** Deciding to adopt means accepting the starter's 5,800 lines as FSG code, and deciding how to track upstream starter changes. The `7f2f733` refresh showed that merging a regenerated scaffold works by hand; an `upgrade` script would make it routine.
