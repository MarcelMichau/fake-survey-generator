# Tell customer and workforce tokens apart by issuer

People sign in through External ID, but the smoke job's managed identity can only get tokens from the workforce tenant. The API accepts both. A policy scheme reads the unvalidated `iss` claim and forwards the request to one of two JWT bearer schemes:

- `ExternalId` validates against the External ID tenant (`Authentication:Schemes:ExternalId`, set by the AppHost from `scripts/external-id.cs`'s outputs) and accepts only delegated tokens, those with `scp`.
- `Bearer` stays the starter's Microsoft.Identity.Web scheme for the workforce tenant and now accepts only app-only tokens, those without `scp`.

The routing claim is only a hint. Each scheme still validates signature, issuer and audience, so a forged `iss` just picks the scheme that rejects it. Restricting each scheme to one kind of token means an app-only token from External ID, or a workforce user's token, gets 401 rather than passing authorization through a role or scope it happens to carry. `IssuerSplitTests` covers each case with two test issuers.

Without `Authentication:Schemes:ExternalId:ValidIssuer`, which is the case locally and in tests, the API keeps the single `Bearer` scheme. The starter used to assume one tenant for every caller, so this change first touched `ApiPlatform` and was recorded as template friction. Since the starter refresh to `7f2f733`, the split lives in the Api host (`CustomerIdentity.cs`) and reaches the platform through the `AddApiPlatform` authentication callback.
