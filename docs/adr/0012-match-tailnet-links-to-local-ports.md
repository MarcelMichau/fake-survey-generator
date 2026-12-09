# Match Tailnet links to the locally published ports

The opt-in Tailscale Service forwards fixed loopback ports. Aspire dashboard links and the tailnet CLI must agree on those ports, including Redis Insight. Vite binds IPv4 because the service forwards to 127.0.0.1 and localhost can resolve to IPv6. The CLI accounts for the local ASP.NET Core development certificate when forwarding and uses Tailscale's background mappings. On macOS the Tailscale settings can install the CLI on PATH.
