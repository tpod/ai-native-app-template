#!/usr/bin/env bash
# Single "is it green" command. Without arguments it runs every stage and prints VERIFY OK: the final check of any work.
# With one stage name it runs only that stage, for quick feedback; AGENTS.md says when to use which. CI uses this to show
# each stage as its own step (.github/workflows/ci.yml). A new stage goes in the case at the bottom, in "all" and in the
# workflow.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
: "${DOTNET_SYSTEM_NET_DISABLEIPV6:=1}"
export DOTNET_SYSTEM_NET_DISABLEIPV6

# On GitHub Actions each test run also writes its results to the run's summary page and a coverage file to
# TestResults/, which ci.yml merges into one report.
test_args=()
if [ "${GITHUB_ACTIONS:-}" = "true" ]; then
  test_args=(
    --report-gh --report-gh-step-summary-sections test-results slow-tests
    --coverage --coverage-output-format cobertura --results-directory "$PWD/TestResults"
  )
fi

build() {
  echo "==> dotnet build"
  dotnet build AppTemplate.slnx
}

# The test stages build what they test (incremental, a few seconds), so one run alone never tests stale binaries.
api() {
  echo "==> dotnet test (sqlite)"
  dotnet test --project tests/AppTemplate.Architecture.Tests "${test_args[@]}"
  dotnet test --project tests/AppTemplate.Api.Tests "${test_args[@]}"
}

# Postgres tests run by default on a container runtime (rootless Podman here). VERIFY_POSTGRES=0 skips them,
# loudly: a skip is printed, never silent, and the run does not count as a full verify.
db() {
  if [ "${VERIFY_POSTGRES:-1}" = "0" ]; then
    skipped="POSTGRES TESTS SKIPPED"
    echo "$skipped"
    return
  fi

  podman_socket="${XDG_RUNTIME_DIR:-/run/user/$(id -u)}/podman/podman.sock"
  if [ -z "${DOCKER_HOST:-}" ] && [ -S "$podman_socket" ]; then
    export DOCKER_HOST="unix://$podman_socket"
  fi
  if [ -z "${DOCKER_HOST:-}" ] || ! curl -sf --max-time 5 --unix-socket "${DOCKER_HOST#unix://}" http://d/_ping >/dev/null; then
    echo "No container runtime: start Podman with 'systemctl --user start podman.socket' and set DOCKER_HOST=unix://\$XDG_RUNTIME_DIR/podman/podman.sock (or run with VERIFY_POSTGRES=0)"
    exit 1
  fi
  echo "==> dotnet test (postgres)"
  dotnet test --project tests/AppTemplate.Api.PostgresTests "${test_args[@]}"
}

# In a subshell, so that the next stage starts at the repo root again.
web() (
  cd src/web
  npm_install

  echo "==> client drift check"
  tmp="$(mktemp)"
  trap 'rm -f "$tmp"' EXIT
  npx openapi-typescript openapi.json -o "$tmp"
  if ! diff -q "$tmp" src/api/schema.d.ts >/dev/null; then
    echo "Client drift: run npm run gen:api in src/web"
    exit 1
  fi

  echo "==> web typecheck, lint, test, build"
  npm run typecheck
  npm run lint
  # A forgotten test.only would skip every other test, here and in the browser tests.
  npm run test -- --allowOnly=false
  npm run build
)

e2e() (
  cd src/web
  npm_install

  echo "==> browser tests"
  npx playwright install --only-shell chromium
  npm run test:e2e -- --forbid-only
)

npm_install() {
  if [ ! -d node_modules ]; then
    echo "==> npm ci"
    npm ci
  fi
}

skipped=""
stage="${1:-all}"

# Call the stages plainly, never with && or || or inside an if: bash would then ignore their failures.
case "$stage" in
  build) build ;;
  api) api ;;
  db) db ;;
  web) web ;;
  e2e) e2e ;;
  all)
    build
    api
    db
    web
    e2e
    ;;
  *)
    echo "Unknown stage '$stage'. Usage: scripts/verify.sh [build|api|db|web|e2e]" >&2
    exit 2
    ;;
esac

if [ "$stage" != "all" ]; then
  if [ -z "$skipped" ]; then
    echo "STAGE OK: $stage. Not a full verify: run scripts/verify.sh before you finish."
  fi
elif [ -n "$skipped" ]; then
  echo "VERIFY INCOMPLETE: $skipped"
else
  echo "VERIFY OK"
fi
