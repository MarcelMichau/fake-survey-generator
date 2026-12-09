# Serve the UI from the API

The API serves the built UI from `wwwroot` with `UseDefaultFiles` and `UseStaticFiles` ahead of authentication, so the page and the API share an origin and no CORS policy is needed. The UI has no client-side routes, so no fallback endpoint is mapped and the starter's rule that every endpoint declares a permission holds unchanged. The browser smoke serves the production build this way.

In local development the AppHost runs the Vite dev server (`ui`), which proxies `/v1` to the API. Copying the build into the API image and choosing the public entry point belong to the Azure deployment milestone.
