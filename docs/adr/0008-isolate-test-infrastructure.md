# Isolate test infrastructure and browser diagnostics

Integration tests use WebApplicationFactory for the API and start only their actual Aspire dependencies. They drop the persistent SQL volume for a clean test run and defer npm installers so integration and acceptance startup cannot mutate the same node_modules concurrently. Redis Insight is deferred in tests and starts automatically in local development.

The AppHost uses the Azure SQL Database container so development and tests can run natively on both x64 and ARM64. It pins the multi-architecture image index digest for reproducible runs because the preview publishes only a mutable latest tag.

Acceptance tests share one Chromium process and serialize contexts because overlapping contexts with different TLS settings have disrupted in-flight requests. CI uses its headless Chromium channel and local runs retain headed debugging. When Playwright reports that Chromium is missing, run `pwsh src/server/FakeSurveyGenerator.Acceptance.Tests/bin/Debug/net11.0/playwright.ps1 install` after a Debug build.

Diagnostic capture runs sequentially with a timeout per capture. A timeout stops waiting, so only the orchestration can attach a completed artifact. Failures during capture are logged while preserving the original test failure.
