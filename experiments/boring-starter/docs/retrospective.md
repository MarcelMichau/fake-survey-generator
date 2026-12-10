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

## Better or worse off

| Area | FSG today | On the starter | Net |
| --- | --- | --- | --- |
| Structure | `Api`, `Application`, `Worker`; one 2,864-line `Application` project holding domain, features and infrastructure | Hosts, building blocks and a Surveys module of vertical slices behind a contracts project; boundaries checked by 46 architecture tests | Better, at the cost of 12 production projects instead of 5 |
| Code owned | 3,985 lines of production C# | 7,580, of which 5,762 are starter platform and hosts | Worse in volume: the platform becomes FSG's to maintain, and later starter fixes don't flow into a project generated from a `dotnet new` template |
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
- **Owning the platform.** Deciding to adopt means accepting the starter's 5,800 lines as FSG code, and deciding whether to track upstream starter changes by hand.
