#!/usr/bin/env bash
# Sourced by a case's scaffold.sh, which the eval runner starts in the run's empty workspace.
set -euo pipefail

EVALS="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
LIBRARY="$(cd "$EVALS/../.." && pwd -P)"

# Prints the first fenced block of a Markdown file that holds the given text.
fence() {
  local block
  block="$(awk -v wanted="$2" '
    /^```/ { if (inside && index(body, wanted)) { printf "%s", body; exit } inside = !inside; body = ""; next }
    inside { body = body $0 "\n" }' "$1")"
  if [ -z "$block" ]; then
    echo "no fence with '$2' in $1" >&2
    return 1
  fi
  printf '%s\n' "$block"
}

copy_orders_api() {
  mkdir -p src/OrdersApi docs
  cp "$LIBRARY/tools/fixtures/qa-sample-api/"{Program.cs,QaSampleApi.csproj} src/OrdersApi/
  cp "$EVALS/scaffold/orders-api.md" docs/
}

commit_workspace() {
  printf 'bin/\nobj/\nbuild/\n.gradle/\nallure-results/\n' > .gitignore
  git init -q
  git add -A
  git -c user.name=Developer -c user.email=developer@example.test -c commit.gpgsign=false commit -qm "Orders API and its test project"
}
