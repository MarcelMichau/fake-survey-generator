# Conceal other users' survey and profile records

Survey detail and profile lookups return the same not-found response for missing records and records owned by someone else. This avoids exposing record existence or personal information. Survey detail caches the shared projection by survey ID and checks ownership after retrieving it, so the cache is independent of the caller. Registration status is checked only for the caller's own account.
