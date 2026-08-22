# Handoff — integration-azure build

This document exists so a fresh session (human or model) can pick this work up without
re-deriving context. It has three parts: the original instruction verbatim, what has been
built and verified (to the extent verification was possible), and what remains with enough
technical detail to continue.

---

## 1. The original instruction (verbatim)

> Act as a solution architect, you want to make a reusable azure functions in .NET better
> version than /mnt/d/development/personal/generic-function-nodejs. This will be a templated
> component that is config driven and connected to azure native infrastructure such as
> servicebus or eventgrid, cosmosdb, etc. So ideally you will have a terraform or bicep that
> clone this function and have a config driven. You only need to plan it out in detail of
> what needs to be done. Create a catalog of reusable functions based on inside
> /mnt/d/development/personal/generic-function-nodejs as your plan. You also want to include
> a facade API that publishes either to event grid or Servicebus queue. That facade API
> should accept valid json format, find a way to make the API endpoint, response
> configurable via config, find a mechanism on how to map the eventcloud schema header
> properties against the input payload. In the instruction, also make sure that the code is
> not committed by Claude instead it should use my github user and the comment should be
> natural like written by human. Create a MD file for just planning. You also need to use
> latest .NET version LTS

### Decisions made while planning (in order, each changed scope)

1. **No NuGet feed.** Shared code is reused via `ProjectReference` inside one repo, not
   published packages. "Cloning" a function happens at the deployment layer, not the source
   layer.
2. **Structure: 13 individual functions, one folder each**, mirroring the source repo's
   layout plus the new `facade` connector. Each connector has its own README describing
   what it does and what infrastructure it needs. The framing is: *each function is a
   microservice — in integration terms, the equivalent of a Boomi connector.* No
   client/company names appear anywhere in the repo.
3. **IaC**: Terraform primary, Bicep as a lagging parity sample.
4. **Scope**: faithful port of all 12 source apps as 12 distinct connectors, plus the new
   `facade` connector (13 total).
5. **Wire compatibility**: greenfield best-practice, not byte-for-byte compatible with the
   Node.js deployment. Known fixes: native Service Bus dead-lettering (not the source's
   `x-dlq` + `TimeToLive=1` re-send hack), non-blocking retry (not the source's in-process
   sleep while holding the SB lock), W3C trace context (not the source's business-key
   `traceId` string).
6. **Runtime**: **.NET 10**, confirmed via `dotnet.microsoft.com/platform/support/policy` as
   the current LTS. Isolated worker model only (.NET 10 has no in-process support). Flex
   Consumption plan (Linux Consumption does not support .NET 10).
7. **Git conventions**: Claude must never run `git commit`/`git push`/`gh pr create`. Commits
   are the repo owner's (`fsetiawan`) to make, with no AI attribution trailers, and commit
   messages/comments should read as ordinary human writing. This is written into
   `CLAUDE.md` at the repo root.
8. The full plan was written to `/home/frans/.claude/plans/fizzy-questing-pillow.md` (approved
   via `ExitPlanMode`) — **that file is the authoritative design document**. This handoff
   summarizes it; the plan file has the full detail (config YAML shapes, the `connector.yaml`
   manifest schema, the CI workflow table, the delivery phase table, etc.). Read it before
   continuing.

### Build history

Work was originally stopped after the facade connector (Phase 2) so a handoff could be
produced. Subsequent sessions resumed and completed Phases 3 and 4. The current repo state
has all 13 connectors implemented and committed.

---

## 2. What has been built

Everything below is written to disk at `/mnt/d/development/personal/integration-azure` and
committed to `main`.

### Phase 0 — Repo scaffold (done)

- `IntegrationAzure.sln`, `Directory.Build.props` (net10.0, nullable, warnings-as-errors,
  analyzers), `Directory.Packages.props` (central package management), `.editorconfig`,
  `global.json` (pins SDK `10.0.100`, `rollForward: latestFeature`), `.gitignore`.
- `CLAUDE.md` — git conventions and repo orientation.
- `README.md` — connector index table, repo layout, prerequisites, getting-started commands.
- `docs/AUTHORING-A-CONNECTOR.md` — the anatomy every connector folder must follow, and how
  `connector-contract.yml` (not yet written — see §3) will check it.
- `scripts/new-connector.sh` — scaffolds a new connector folder from an existing one.

**Toolchain caveat**: this environment originally had only **.NET 8 SDK (8.0.130)**
installed. The .NET 10 SDK (10.0.400) has since been installed locally via
`dotnet-install.sh` into `~/.dotnet`, and `dotnet build`/`dotnet test` pass against the
committed code. Azure Functions Core Tools and Terraform are still not installed locally.

### Phase 1 — Shared core libraries (done)

All under `shared/`, all added to the `.sln`, all referencing each other only via
`ProjectReference`:

- `Integration.Abstractions` — `PipelineEnvelope`, `BlobLocation`, `LedgerStatus`,
  `PipelineLedgerRecord`, `IPipelineLedger`, `IExpressionEvaluator`.
- `Integration.Core` — config provider, configuration flattener, FluentValidation options,
  expression evaluator, ledger, resilience pipelines, dead-letter helper, telemetry, health
  probes, blob-lease lock, DI registration helpers.
- `Integration.Connectors.Sftp` — SFTP client with regex/min-age filter, atomic upload,
  flag files.
- `Integration.Connectors.Crypto` — PGP encrypt/decrypt via PgpCore.
- `Integration.Connectors.Archive` — zip compress/decompress with zip-bomb guards.
- `Integration.Connectors.Http` — authenticators, `AuthenticatedApiClient`,
  `EventGridSinkClient`.
- `Integration.Transform` — `CsvToJson`, `JsonToJson`, `Xslt`, `HttpTransformer`
  implementations.
- `tests/Integration.Core.Tests` — xUnit v3 tests for expression evaluator, ledger id
  factory, configuration flattener, token templates.

### Phase 2 — Facade connector (done)

`functions/facade/` — full HTTP catch-all ingress connector: route matching, auth
(none/functionKey/aadJwt/apiKey/hmac), JSON Schema validation, idempotency, CloudEvent
mapping, Event Grid + Service Bus sinks, response templating, health endpoints.

### Phase 3 — Ingress + processing connectors (done)

- `publish` — timer-triggered SFTP poll with blob-lease singleton.
- `preprocessing` — PGP decrypt.
- `subscription` — event router with `when/then/otherwise` route table.
- `decompress` — archive extraction with zip-bomb guards.
- `transformation` — multi-input transform via registry.
- `compress` — deterministic zip.
- `postprocessing` — PGP encrypt + ledger mark-`Ready`.

### Phase 4 — Egress connectors (done)

- `delivery` — sequenced SFTP delivery with non-blocking scheduled requeue.
- `sender` — unsequenced SFTP delivery + optional Event Grid completion event.
- `sequence` — ordering gate.
- `apidelivery` — Durable Functions paged REST delivery.
- `webhookdelivery` — ordered webhook POSTs.

Each connector folder follows the anatomy described in
`docs/AUTHORING-A-CONNECTOR.md` (`README.md`, `connector.yaml`, csproj, `Program.cs`,
`host.json`, `Functions/`, `Options/`, `config/*.schema.json` + `*.sample.yaml`,
`infra/*.tf`, `tests/`).

---

## 3. What remains

This is everything from the approved plan not yet touched.

### Phase 5 — IaC + CI/CD

#### Phase 5a — Shared Terraform modules (done)

- `infra/terraform/modules/platform/` — resource group, Flex Consumption plan, storage
  account + config container, Service Bus namespace, serverless Cosmos account + database,
  Log Analytics, Application Insights, Key Vault. `terraform validate` passes.
- `infra/terraform/modules/connector-app/` — generic wrapper around
  `azurerm_linux_function_app` (.NET 10 isolated worker) with system-assigned managed
  identity, managed-identity storage access, and the storage RBAC the Functions host needs
  to boot. `terraform validate` passes.
- Design doc: `docs/superpowers/specs/2026-08-01-phase5-platform-connector-app-iac-design.md`.

#### Phase 5b — Composition, environments, Bicep, workflows

**Done so far:**

- All 13 per-connector `functions/*/infra/*.tf` modules — refactored to call
  `modules/connector-app`, keeping only connector-specific resources. `terraform validate`
  passes for every module.
- `infra/terraform/envs/{dev,tst,prd}/` — environment compositions deploying the platform
  module + a sample facade instance.
- `integrations/sample-facade.yaml` — first sample integration file.
- `.github/workflows/` — `ci.yml`, `connector-contract.yml`, `config-validate.yml`,
  `infra.yml`, `deploy.yml`, `codeql.yml`.
- Validation scripts — `.github/scripts/validate-connectors.py` and
  `.github/scripts/validate-configs.py`.

**Done:**

- `infra/terraform/modules/integration/` — generic module that reads `integrations/*.yaml`
  and composes connector instances per `flow:`, calling the per-connector infra modules.
  `terraform validate` passes.
- `infra/bicep/` — minimal parity sample (`main.bicep`, `deploy.sh`, `README.md`).

### Phase 6 — Ops tooling + docs (not started)

- `docs/ARCHITECTURE.md`
- `docs/CONNECTOR-CATALOG.md`
- `docs/CONFIGURATION.md`
- `docs/FACADE.md`
- `docs/OPERATIONS.md`
- `docs/MIGRATION-FROM-NODEJS.md`

### Missing tests

- `functions/facade/tests/Facade.Tests/` — empty (only `.gitkeep`). The plan calls out
  snapshot tests for `CloudEventMapper` as the highest-value tests in the repo.
- `tests/Integration.E2E.Tests/` — empty.

---

## 4. Things the next session should verify or decide, not assume correct

- **Build verification.** The repo now compiles cleanly with the .NET 10 SDK (10.0.400)
  and all committed unit tests pass. The `JsonPath.Net`, `JsonSchema.Net`, Azure Functions
  worker, and isolated-worker + ASP.NET Core integration patterns used in the code are
  compatible with the pinned package versions.
- **Security patch applied.** `SSH.NET` was bumped from `2024.2.0` to `2026.0.0` in
  `Directory.Packages.props` to resolve the high-severity vulnerability
  [GHSA-q939-rpr3-3284](https://github.com/advisories/GHSA-q939-rpr3-3284), which was
  being treated as a build error under warnings-as-errors.
- **The plan's "Liquid" transformer became `JsonToJsonTransformer`.** If a real Liquid
  engine is genuinely needed, add it as a new `Integration.Transform` implementation and
  pin its version in `Directory.Packages.props`.
- **`docs/FACADE.md`, `docs/ARCHITECTURE.md`, etc. are referenced from code comments and
  READMEs but don't exist yet.** Search for `docs/` references before assuming a doc is
  missing by accident vs. by plan.
- **Claude must not run git commit/push/PR commands.** If preparing a commit, output the
  suggested message as text for review only.

---

## 5. Suggested next steps, in order

1. Phase 5 is complete. Move on to Phase 6 (docs) and the missing test suites
   (`Facade.Tests`, `tests/Integration.E2E.Tests`).
