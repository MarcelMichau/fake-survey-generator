# Link Auth0 users by verified email

FSG's users are keyed by their Auth0 subject (`auth0|…` for passwords, `google-oauth2|…` for Google). External ID gives each person a new object ID, so moving the data has to connect the two. The data-import milestone will link them by verified email address. Users are imported with their Auth0 subject. The first time someone registers from an External ID token whose verified `email` matches an imported user that hasn't been linked yet, registration attaches the new object ID to that user rather than creating another. Ownership then carries over without a bulk import of credentials.

Only verified addresses can be trusted: External ID verifies an address with a one-time code at sign-up, and Auth0's `email_verified` must be true for the imported user. An unverified or missing address, or two Auth0 accounts sharing one address, can't be linked automatically and needs a decision during the import. No code is written for this yet.
