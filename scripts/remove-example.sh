#!/usr/bin/env bash
# Removes the housing example, so that only the framework is left: scripts/remove-example.sh
#
# Deletes the paths below, and in shared files everything between the comments "example:start" and "example:end" and
# every line that ends with the comment "example:line". Then creates the InitialCreate migrations again and regenerates the
# OpenAPI document and the web client. CI runs this on every pull request, so keep both the list and the markers complete.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
: "${DOTNET_SYSTEM_NET_DISABLEIPV6:=1}"
export DOTNET_SYSTEM_NET_DISABLEIPV6

# SkillLintTests reads this list: skills may name these paths also after they are gone.
example_paths=(
  src/AppTemplate.Domain/Buildings
  src/AppTemplate.Domain/Contractors
  src/AppTemplate.Domain/Homes
  src/AppTemplate.Domain/Repairs
  src/AppTemplate.Domain/WorkOrders
  src/AppTemplate.Api/Features/Buildings
  src/AppTemplate.Api/Features/Contractors
  src/AppTemplate.Api/Features/Homes
  src/AppTemplate.Api/Features/Repairs
  src/AppTemplate.Api/Features/WorkOrders
  src/AppTemplate.Api/Data/BuildingConfiguration.cs
  src/AppTemplate.Api/Data/ContractorConfiguration.cs
  src/AppTemplate.Api/Data/HomeConfiguration.cs
  src/AppTemplate.Api/Data/RepairConfiguration.cs
  src/AppTemplate.Api/Data/WorkOrderConfiguration.cs
  src/web/src/api/housing-queries.ts
  src/web/src/api/housing-queries.test.ts
  src/web/src/components/job-list.tsx
  src/web/src/components/new-job.tsx
  src/web/src/components/repair-list.tsx
  src/web/src/components/repair-steps.tsx
  src/web/src/components/report-repair.tsx
  src/web/src/lib/contractor-items.tsx
  src/web/src/lib/housing-items.tsx
  src/web/src/lib/housing-labels.ts
  src/web/src/lib/job-items.tsx
  src/web/src/lib/repair-items.tsx
  src/web/src/pages/building-detail-page.tsx
  src/web/src/pages/buildings-page.tsx
  src/web/src/pages/contractor-detail-page.tsx
  src/web/src/pages/contractors-page.tsx
  src/web/src/pages/home-detail-page.tsx
  src/web/src/pages/job-detail-page.tsx
  src/web/src/pages/jobs-page.tsx
  src/web/src/pages/my-repairs-page.tsx
  src/web/src/pages/repair-detail-page.tsx
  src/web/src/pages/repairs-page.tsx
  src/web/e2e/buildings.spec.ts
  src/web/e2e/contractors.spec.ts
  src/web/e2e/jobs.spec.ts
  src/web/e2e/record-pages.spec.ts
  src/web/e2e/repairs.spec.ts
  tests/AppTemplate.Api.Tests/Features/Housing
  tests/AppTemplate.Api.PostgresTests/HousingNamesTests.cs
  tests/AppTemplate.Architecture.Tests/ScheduledInputs/close_repair.json
  tests/AppTemplate.Api.PostgresTests/HistoryCauseMigrationTests.cs # tests one of the deleted migrations
)

if [ -n "$(git status --porcelain)" ]; then
  echo "Commit your changes first: this script deletes and rewrites files." >&2
  exit 1
fi

missing=0
for path in "${example_paths[@]}"; do
  if [ ! -e "$path" ]; then
    echo "Not found: $path" >&2
    missing=$((missing + 1))
  fi
done
if [ "$missing" -eq "${#example_paths[@]}" ]; then
  echo "The example has been removed already." >&2
  exit 1
fi
if [ "$missing" -gt 0 ]; then
  echo "The list in this script does not match the repository. Nothing was changed." >&2
  exit 1
fi

# Drops the marked parts. Blank lines around them become one, and none is left before a closing bracket.
strip='
  function fail(text) { print FILENAME ":" FNR ": " text > "/dev/stderr"; failed = 1; exit 1 }
  /example:start/ { if (inside) fail("example:start inside another one"); inside = 1; cut = 1; next }
  /example:end/   { if (!inside) fail("example:end without example:start"); inside = 0; next }
  inside || /example:line/ { if (!inside) cut = 1; next }
  /^[[:space:]]*$/ { blank++; next }
  {
    if (blank && !(cut && /^[[:space:]]*[]})]/)) for (i = cut ? 1 : blank; i > 0; i--) print ""
    blank = 0; cut = 0; print
  }
  END { if (!failed && inside) fail("example:start without example:end") }
'
mapfile -t marked < <(git grep -lE 'example:(start|end|line)' -- src tests .github AGENTS.md)
stripped="$(mktemp -d)"
trap 'rm -rf "$stripped"' EXIT
# All of them first, so that a broken marker stops the script before it has changed anything.
for file in "${marked[@]}"; do
  mkdir -p "$stripped/$(dirname "$file")"
  awk "$strip" "$file" >"$stripped/$file"
done

echo "==> deleting the example"
git rm -rq "${example_paths[@]}" src/AppTemplate.Api/Data/Migrations
for file in "${marked[@]}"; do
  if [ -e "$file" ]; then
    cat "$stripped/$file" >"$file" # keeps the mode of the file
  fi
done
sed -i 's#"TimeZone": "Europe/London"#"TimeZone": "UTC"#' src/AppTemplate.Api/appsettings.json

echo "==> creating the migrations again"
dotnet build AppTemplate.slnx
scripts/add-migration.sh InitialCreate

echo "==> regenerating the OpenAPI document and the web client"
scripts/update-openapi.sh
(
  cd src/web
  [ -d node_modules ] || npm ci
  npm run gen:api
)

echo "The example is gone. Next: scripts/verify.sh, then commit."
