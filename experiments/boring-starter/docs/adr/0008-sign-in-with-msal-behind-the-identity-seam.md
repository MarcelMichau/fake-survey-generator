# Sign in with MSAL behind the identity seam

In Azure the UI signs in with `@azure/msal-browser` against the starter's workforce Entra tenant, behind the same `useIdentity()` interface the development-token provider implements (experiment ADR 0004). `IdentityProvider` picks the implementation from the runtime client config (experiment ADR 0007). Components and queries don't know which one is active.

- Sign-in, consent and sign-out are full-page redirects to the UI root, with MSAL's cache in session storage, matching FSG's session-scoped queries (FSG ADR 0005).
- `getAccessTokenSilently` asks for the two survey scopes. When Entra needs interaction, it starts a token redirect.
- The user's subject is the `oid` claim, matching the API's actor.

`entra.bicep` registers the UI as its own SPA application, with the API root as its only redirect URI. `entra-preauth.bicep` pre-authorizes it for the API's delegated survey scopes, but not the `*.Audit.*` scopes, which only the Scalar docs client keeps. Entra puts every pre-authorized scope in the token whatever the client requests, so pre-authorizing the audit scope would have let every tenant user read the audit trail with a UI token. A separate registration keeps the UI's consent and redirect URIs apart from the API docs, and External ID will replace only this one.

Workforce access tokens carry `name` but not `email` unless the resource application asks for it, so the API registration declares `email` as an optional access-token claim. Without it, registration from token claims returns 422 in Azure. Entra fills the claim from the user's `mail` property. A tenant member with no mailbox, or no `mail` set, still gets no `email` claim. Starter apps that need the user's email will hit this, and it's recorded as template friction.
