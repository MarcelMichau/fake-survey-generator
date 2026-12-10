#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
repo="$(cd "$root/../.." && pwd)"
logs="${VERIFY_LOGS:-$(mktemp -d "${TMPDIR:-/tmp}/fsg-experiment-verify.XXXXXX")}"
mkdir -p "$logs"
cd "$root"

run() {
  local name="$1"
  shift
  printf '%-34s' "$name"
  if "$@" >"$logs/$name.log" 2>&1; then
    echo "ok   $(grep -hoE 'succeeded: [0-9]+|Tests +[0-9]+ passed[^)]*\)|Comment lint passed.*|API contracts match.*|SQL after the smoke.*|API image .*' "$logs/$name.log" | tail -1)"
  else
    echo "FAIL (log: $logs/$name.log)"
    tail -40 "$logs/$name.log"
    exit 1
  fi
}

comment_lint() {
  local venv="$logs/comment-lint-venv"
  python3 -m venv "$venv"
  "$venv/bin/python" -m pip install --quiet -r "$repo/tools/comment-lint/requirements.txt"
  (cd "$repo" && "$venv/bin/python" tools/comment-lint/lint.py)
}

dotnet_test() {
  dotnet test --project "$1" --no-build
}

ui() {
  (cd src/client/ui && "$@")
}

api_image() {
  dotnet aspire do build-api --apphost src/Hosts/FakeSurveyGenerator.AppHost/FakeSurveyGenerator.AppHost.csproj \
    --environment dev --non-interactive --nologo
  local platform container files
  platform="$(docker image inspect api:latest --format '{{.Os}}/{{.Architecture}}')"
  container="$(docker create --platform "$platform" api:latest)"
  files="$(docker cp "$container:/app/wwwroot" - | tar -t)"
  docker rm "$container" >/dev/null
  grep -qx 'wwwroot/index.html' <<<"$files"
  grep -qE '^wwwroot/assets/index-.+\.js$' <<<"$files"
  echo "API image $platform serves the UI from /app/wwwroot ($(grep -c . <<<"$files") entries)"
}

echo "Docker: $(docker info --format '{{.Architecture}}')   logs: $logs"
run comment-lint comment_lint
run dotnet-restore bash -c "dotnet tool restore --disable-parallel && dotnet restore FakeSurveyGenerator.slnx"
run dotnet-build dotnet build FakeSurveyGenerator.slnx --no-restore --disable-build-servers
run unit-surveys dotnet_test tests/Modules/Surveys/FakeSurveyGenerator.Surveys.Tests
run unit-building-blocks dotnet_test tests/FakeSurveyGenerator.BuildingBlocks.Tests
run architecture dotnet_test tests/FakeSurveyGenerator.ArchitectureTests
run contracts dotnet_test tests/FakeSurveyGenerator.ContractTests
run sql-integration dotnet_test tests/Modules/Surveys/FakeSurveyGenerator.Surveys.IntegrationTests
run system dotnet_test tests/FakeSurveyGenerator.SystemTests
run npm-ci bash -c "(cd tools/api-contracts && npm ci --no-audit --no-fund) && (cd src/client/ui && npm ci --no-audit --no-fund)"
run ui-contract-drift ui npm run check:api
run ui-build ui env VITE_APP_VERSION=experiment-verify npm run build
run ui-chromium-install ui npx playwright install chromium
run ui-tests ui npx vitest --run
run browser-smoke dotnet run --project tests/FakeSurveyGenerator.BrowserSmoke --no-build -- src/client/ui
run api-image api_image
echo "All checks passed."
