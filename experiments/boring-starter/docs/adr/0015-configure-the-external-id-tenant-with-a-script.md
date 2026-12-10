# Configure the External ID tenant with a script

The AppHost's Graph Bicep deploys into the subscription's workforce tenant. Reaching the External ID tenant from Bicep would need a tenant-scope deployment there, which needs Owner at the tenant root, and a Global Administrator only gets that by elevating access. Graph Bicep also can't create user flows. So `scripts/external-id.cs` configures the tenant through Microsoft Graph, and every step is safe to rerun:

1. `setup` creates the tenant from `infra/external-id/` when it's missing.
2. It upserts the API registration by unique name, with the module scopes and user roles at fixed IDs derived from their names, `api://<appId>` as its identifier, and `email` as an optional access-token claim.
3. It registers the UI and the API docs as single-page apps and grants tenant-wide admin consent: survey read and write for the UI, and every scope for the docs.
4. It creates an email-and-password sign-up flow that collects a display name, and links both clients to it.
5. It writes the IDs to an env file as `Parameters__external_id_*` for `aspire deploy`. None of them is a secret.

`assign-auditor`, `create-user` and `teardown` reuse the same sign-in. The script asks for a device-code Graph token through Microsoft Graph Command Line Tools with the six scopes it needs, because the Azure CLI's token has no user-flow permissions. `teardown` deletes the user flows, applications and users other than the signed-in administrator, then the Microsoft Graph Command Line Tools service principal that the first consent created, then the tenant resource and its resource group. That's the order Microsoft requires: the tenant refuses deletion with `ActiveServicePrincipal` while that service principal exists, though the built-in Microsoft service principals every tenant has don't block it.
