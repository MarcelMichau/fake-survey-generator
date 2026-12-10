# Copy the UI build into the API image

In Azure the API serves the UI from `/app/wwwroot` (experiment ADR 0006). The AppHost declares the Vite app once. Locally it runs the dev server. When publishing, `api.PublishWithContainerFiles(ui, "wwwroot")` builds the Vite app in a build-only image and copies its `dist` into the API image, so a deploy stays a single `aspire deploy` and the UI gets no container app of its own.

Container Apps runs `linux/amd64`. Aspire builds the API with the .NET SDK, which cross-targets without emulation. It then layers the UI files in with a generated Dockerfile (`FROM ui AS ui_stage` … `FROM api`), and that build runs for `linux/amd64`. A generated Node build stage would need amd64 emulation on an ARM64 workstation, and an arm64 UI image can't be used for the amd64 layer. The AppHost therefore:

- runs the UI's generated build stage on `--platform=$BUILDPLATFORM node:24-slim`, set with `WithDockerfileBaseImage`, so `npm ci` and `vite build` run natively on any build machine;
- adds a final `FROM scratch` stage holding only `/app/dist`, which BuildKit produces for the target platform, so the amd64 layer build can resolve it.

The output is plain static files, so the build platform doesn't affect it. `scripts/verify.sh` builds the Dev API image and checks that it contains `wwwroot/index.html` and the bundled script.
