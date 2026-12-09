# Make user registration idempotent

Registration takes the caller's profile from the request context. The identity provider can omit profile claims, so the UserInfo adapter supplies empty strings and registration validates the fields it needs. Concurrent registrations can both miss the initial lookup. The unique external identity index decides the winner, and the losing request can return that registration.
