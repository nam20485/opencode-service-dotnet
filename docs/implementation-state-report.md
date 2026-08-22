# Implementation State Report — opencode-service-dotnet

Date: 2026-08-22 · Branch reviewed: `development` (with uncommitted changes) · Reviewer: automated code review

## Summary

The solution is a .NET 10 + Aspire 13.4.6 scaffold for hosting/developer-tooling around the
[`opencode`](https://opencode.ai) server. The orchestration shell (AppHost, ServiceDefaults, Web
frontend with Swagger UI + reverse proxy) is in place and functional; the actual API surface
(ApiService), packaging/CI, curated API documentation, and test depth are not yet implemented.

| Area | State | Completion |
|---|---|---|
| AppHost orchestration | Working | ~95% |
| ServiceDefaults | Working (template) | ~100% |
| Web frontend (Blazor + Swagger UI + YARP proxy) | Working, dev-only | ~70% |
| ApiService | Skeleton, zero live endpoints | ~5% |
| OpenAPI spec | Canonical machine-generated spec only | ~30% |
| Tests | 1 Aspire integration test | ~10% |
| CI/CD | None | 0% |
| NuGet packaging | None | 0% |
| ReDoc | None | 0% |

## Per-project detail

### opencode-service-dotnet.AppHost — ~95% complete

Implemented:

- Redis resource (`cache`), `opencode serve` executable resource on port 4096 with
  `OPENCODE_SERVER_PASSWORD` injected (shared with consumers so server and clients agree).
- ApiService and Web projects wired with health checks, references, and `WaitFor` ordering.

Remaining: nothing structural; container publishing (GHCR) not configured (out of current scope).

### opencode-service-dotnet.ServiceDefaults — ~100% complete

Standard Aspire defaults: OpenTelemetry (metrics + tracing, OTLP exporter opt-in via
`OTEL_EXPORTER_OTLP_ENDPOINT`), health checks (`/health`, `/alive`, Development-only), service
discovery, HTTP resilience. No changes needed.

### opencode-service-dotnet.Web — ~70% complete

Implemented:

- Blazor Server template (Home/Counter/Error pages, NavMenu; `Weather.razor` and
  `WeatherApiClient.cs` deleted in the working tree).
- Redis output caching (`AddRedisOutputCache("cache")`).
- **Development-only** Swagger UI at `/swagger` rendering the canonical opencode spec
  (`openapi/opencode-openapi.json` copied to output; served at `/opencode-openapi.json` with an
  injected relative `servers` entry).
- **Development-only**, in-code YARP reverse proxy: `/opencode-proxy/{**}` → opencode server,
  stripping the prefix and injecting `Authorization: Basic …` server-side so the password never
  reaches the browser and no CORS is needed.

Remaining:

- YARP config is hardcoded in `Program.cs` (`LoadFromMemory`) and dev-only — not a
  production-capable gateway (no appsettings config, no ApiService route, no cluster health
  checks).
- No ReDoc.
- Swagger UI renders the raw canonical spec (minimal descriptions, no examples, no security
  metadata).

### opencode-service-dotnet.ApiService — ~5% complete

Implemented:

- `AddServiceDefaults()`, `AddProblemDetails()`, `AddOpenApi()` (mapped dev-only).

Remaining (effectively everything):

- All template endpoints are commented out; **zero live endpoints**.
- References the `OpenCode.ApiClient 0.1.0` NuGet package but never uses it (dead dependency).
- No client wiring (`AddOpenCodeClient`), no endpoints such as `/opencode/info`.

### opencode-service-dotnet.Tests — ~10% complete

Implemented:

- One Aspire integration test (`WebTests.cs`) booting the AppHost and asserting the Web root
  returns 200. xunit v3 + `coverlet.collector` already referenced.

Remaining:

- No Moq, no bunit, no unit/component tests, no coverage report generation, no coverage
  threshold enforcement (AGENTS.md requires >85%).
- No live smoke test against the opencode server.

### Cross-cutting

- **OpenAPI**: `openapi/opencode-openapi.json` (1.6 MB) is the canonical machine-generated
  opencode server spec — correct but documentation-poor (no descriptions/examples/security/
  servers/tags metadata). No curated spec exists.
- **CI/CD**: no `.github/` directory at all. `validation.sh` (build → gitleaks scan → test)
  exists and fails fast, but mirrors no pipeline yet.
- **NuGet**: no packable project; `nuget.config` points at nuget.org plus a dead local feed
  (`localhost:5555`).

## Gap checklist → planned workstreams

| Gap | Workstream |
|---|---|
| Implementation-state documentation | 0 — this report |
| No packable client SDK; dead `OpenCode.ApiClient` dependency; no CI | 1 — Kiota client from curated spec, pack + publish to GitHub Packages via new `.github/workflows/ci.yml` |
| Documentation-poor canonical spec | 2 — curated maxed-out OpenAPI 3.1 spec (`openapi/opencode-api.openapi.json`) |
| Thin test suite, no coverage gate | 3 — xunit + bunit + Moq + coverage HTML report, >85% gate |
| No ReDoc | 4 — Swashbuckle ReDoc at `/redoc` |
| Dev-only, hardcoded YARP proxy | 5 — production-capable YARP gateway (appsettings config, ApiService route, cluster health checks, all environments) |
