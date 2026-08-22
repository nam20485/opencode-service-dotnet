#!/usr/bin/env bash
# Regenerates the Kiota C# client (opencode-service-dotnet.Client/Generated) from the
# curated OpenAPI spec. Requires the kiota CLI: dotnet tool install --global Microsoft.OpenApi.Kiota
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

kiota generate \
  -l CSharp \
  -d openapi/opencode-api.openapi.json \
  -c Client \
  -n OpenCode.Client \
  -o opencode-service-dotnet.Client/Generated \
  --co \
  --ebc
