# Bind identity services to their hosting context

The API resolves the caller through the request access token and the OAuth UserInfo endpoint. Workers register a system identity service because they run without an HTTP context. Dapr secret configuration relies on DAPR_HTTP_PORT supplied by an attached sidecar. Build-time OpenAPI generation registers endpoints without starting live infrastructure.

The shared host-builder extensions live in Microsoft.Extensions.Hosting so hosts can discover them alongside the framework's extensions. The namespace inspection is suppressed at that declaration.
