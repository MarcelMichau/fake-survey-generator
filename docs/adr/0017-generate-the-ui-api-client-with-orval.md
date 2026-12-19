# Generate the UI API client with Orval

Use Orval to generate Fetch operations and TypeScript models from the ASP.NET Core OpenAPI 3.2 export. This replaces the previous OpenAPI generator and runtime client, and the generated client compiles with the UI's TypeScript 7 toolchain. Orval runs in the separate contract tooling package. The UI uses the browser's Fetch API at runtime.

The shared requester supplies Auth0 credentials for authenticated operations and forwards cancellation. TanStack Query owns registration readiness and user-scoped caching. Keep the generated source checked in so CI can detect drift against the server contract. An HTTP error with a non-JSON body retains its status and has no typed response data.

The PR records the migration comparison and dependency evaluation for the originating issue. [Issue #2861](https://github.com/MarcelMichau/fake-survey-generator/issues/2861) · [PR #2889](https://github.com/MarcelMichau/fake-survey-generator/pull/2889)
