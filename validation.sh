#!/usr/bin/env bash
# validation.sh — local CI gate for opencode-service-dotnet (.NET 10 + Aspire).
#
# Mirrors the AGENTS.md validation policy: build -> scan -> test, failing fast on the first error.
# No CI pipeline config exists in this repo yet, so these are the chosen defaults for a .NET
# solution: build the solution, scan for secrets with gitleaks (if installed), run the test suite.

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"

SOLUTION="opencode-service-dotnet.slnx"

echo "== build =="
dotnet build "$SOLUTION" -c Release

echo "== scan =="
if command -v gitleaks >/dev/null 2>&1; then
    # Scan the working tree for secrets (--no-git so uncommitted/untracked files are included).
    # .gitleaks.toml excludes build output and machine-local tooling state (.opencode/, .kilo/, ...).
    gitleaks detect --source . --no-git --config .gitleaks.toml -v
else
    echo "gitleaks not found; skipping secret scan (install gitleaks for the full gate)"
fi

echo "== test =="
dotnet test "$SOLUTION" -c Release --no-build
