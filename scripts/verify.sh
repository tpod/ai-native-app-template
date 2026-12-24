#!/usr/bin/env bash
# Single "is it green" command. Without arguments it runs every stage and prints VERIFY OK: the final check of any work.
# With one stage name it runs only that stage, for quick feedback; AGENTS.md says when to use which. CI uses this to show
# each stage as its own step, .NET and web in separate jobs (.github/workflows/ci.yml). A new stage goes in the case at the bottom, in "all" and in the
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
# VERIFY_NO_BUILD=1 skips that, for a caller that has just run the build stage: "all" below, and CI.
if [ "${VERIFY_NO_BUILD:-0}" = "1" ]; then
  test_args+=(--no-build)
fi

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

  echo "==> the bundle holds no development sign-in"
  # A text of that page. Look for it in the source too, or this check would pass for ever once the text changes.
  local text='No password: development only.'
  grep -qF "$text" src/dev/sign-in-page.tsx
  # 1 is "not found". Anything higher is a failed search, which says nothing about the bundle.
  local found=0
  grep -rlF "$text" ../AppTemplate.Api/wwwroot || found=$?
  if [ "$found" -gt 1 ]; then
    echo "Could not search the production bundle in src/AppTemplate.Api/wwwroot"
    exit 1
  fi
  if [ "$found" -eq 0 ]; then
    echo "The production bundle contains the development sign-in page: load it only behind import.meta.env.DEV"
    exit 1
  fi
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

# Runs the given stages at the same time, prints the output of each when it is done, and fails if any of them failed.
# Only for stages that write no file another one reads.
together() {
  local name failed=()
  logs="$(mktemp -d)"
  trap stop_stages EXIT
  echo "==> $* (at the same time; the output follows per stage)"
  set -m # a process group per stage, so that stop_stages also reaches the processes a stage started
  for name in "$@"; do
    "$name" >"$logs/$name" 2>&1 </dev/null &
    running[$name]=$!
  done
  set +m

  for name in "$@"; do
    wait "${running[$name]}" || failed+=("$name")
    unset "running[$name]"
    cat "$logs/$name"
  done
  if [ "${#failed[@]}" -gt 0 ]; then
    echo "VERIFY FAILED: ${failed[*]}"
    exit 1
  fi
}

# Also runs when the script is interrupted: a stage must not go on in the background.
stop_stages() {
  local pid
  for pid in "${running[@]}"; do
    kill -- "-$pid" 2>/dev/null || true
  done
  rm -r "$logs"
}

declare -A running=()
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
    test_args+=(--no-build)
    if [ "${VERIFY_POSTGRES:-1}" = "0" ]; then
      db # sets "skipped", which a stage in the background cannot
      together api web
    else
      together api db web
    fi
    e2e # alone: browsers beside the other stages would not fit in a small machine's memory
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
