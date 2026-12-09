# Leave health endpoints off outside development

The shared Aspire defaults expose readiness and liveness endpoints in development. A non-development host needs an explicit decision about how probes are exposed and protected before enabling them.
