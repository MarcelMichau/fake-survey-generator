# Take the registration profile from the token

Registration reads the display name from the `name` claim and the email from the `email` claim. JwtBearer maps the email claim to `ClaimTypes.Email`, so both names are read. The subject comes from the authenticated actor (`oid`, else `sub`). The request has no body, so a caller can't register someone else's profile. If a profile claim is missing, registration returns 422 `surveys.empty-text` and saves nothing.

The UI gets its token through a `useIdentity()` seam with the shape the Auth0 hook had. Until Entra External ID is integrated, the only implementation keeps a development token in session storage (`scripts/dev-token.cs -- --scope Surveys.Read --scope Surveys.Write --name <name> --claim name=<name> --claim email=<email>`). Tests and the browser smoke inject test JWTs signed by the test key.

Only delegated users (tokens with scopes) can register or use surveys. A service token, or a user who hasn't registered, gets 403. Reading, listing and deleting are scoped to the registered owner, and another owner's survey returns the same 404 as a missing one.
