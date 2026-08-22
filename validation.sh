#!/usr/bin/env bash
# validation.sh — local CI gate for opencode-service-dotnet (.NET 10 + Aspire).
#
# Mirrors the AGENTS.md validation policy: build -> scan -> test, failing fast on the first error.
# Mirrors .github/workflows/ci.yml: build, gitleaks scan, tests with coverage + >85% line
# coverage gate (ReportGenerator HTML report under TestResults/CoverageReport/).

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"

SOLUTION="opencode-service-dotnet.slnx"
TESTS="opencode-service-dotnet.Tests/opencode-service-dotnet.Tests.csproj"
COVERAGE_THRESHOLD=85

echo "== build =="
dotnet build "$SOLUTION" -c Release

echo "== scan =="
# gitleaks is required: CI always runs it, and silently skipping locally would let
# unscanned changes "pass validation".
if ! command -v gitleaks >/dev/null 2>&1; then
    echo "gitleaks not found; required for the scan step." >&2
    echo "Install: https://github.com/gitleaks/gitleaks#installing (e.g. go install github.com/gitleaks/gitleaks/v8@latest)" >&2
    exit 1
fi
# Scan the working tree for secrets (--no-git so uncommitted/untracked files are included).
# .gitleaks.toml excludes build output and machine-local tooling state (.opencode/, .kilo/, ...).
gitleaks detect --source . --no-git --config .gitleaks.toml -v

echo "== test (coverage + ${COVERAGE_THRESHOLD}% gate) =="
dotnet test "$TESTS" -c Release --no-build \
    /p:CollectCoverage=true \
    /p:CoverletOutput=TestResults/coverage \
    /p:CoverletOutputFormat=cobertura

# ReportGenerator converts coverlet output to HTML/summary (same install as CI).
if ! command -v reportgenerator >/dev/null 2>&1; then
    echo "reportgenerator not found; installing dotnet-reportgenerator-globaltool..."
    dotnet tool install --global dotnet-reportgenerator-globaltool --version 5.5.10
fi

# HTML + summary coverage reports. Generated code (Kiota client, source generators, obj/)
# is excluded from the gate: it is machine-produced, not hand-maintained.
reportgenerator \
    -reports:"opencode-service-dotnet.Tests/TestResults/coverage.cobertura.xml" \
    -targetdir:TestResults/CoverageReport \
    -reporttypes:"Html;TextSummary" \
    -fileFilters:"-**/Generated/**;-**/obj/**;-**/*.g.cs"

LINE_COVERAGE="$(grep -oE 'Line coverage: [0-9]+(\.[0-9]+)?' TestResults/CoverageReport/Summary.txt | grep -oE '[0-9]+(\.[0-9]+)?')"
echo "line coverage: ${LINE_COVERAGE}% (gate: ${COVERAGE_THRESHOLD}%)"
if awk -v cov="$LINE_COVERAGE" -v gate="$COVERAGE_THRESHOLD" 'BEGIN { exit (cov >= gate) ? 0 : 1 }'; then
    echo "coverage gate passed"
else
    echo "coverage gate FAILED: ${LINE_COVERAGE}% < ${COVERAGE_THRESHOLD}% (hand-written code, generated code excluded)" >&2
    exit 1
fi
