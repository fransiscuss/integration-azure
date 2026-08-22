# Phase 6 — Documentation and Missing Test Suites

## 1. Objective

Complete the remaining work from the approved integration-azure plan:

- Implement the two missing test suites (`Facade.Tests`, `Integration.E2E.Tests`).
- Write the six Phase 6 documentation files referenced throughout the repo but not yet created.

Tests are built first; docs are written afterward so they describe verified behavior.

## 2. Background

The repo now contains all 13 connectors, shared libraries, Terraform modules, and CI/CD workflows. The handoff (`docs/HANDOFF.md`) identifies two gaps:

1. `functions/facade/tests/Facade.Tests/` is empty except for `.gitkeep`. Snapshot tests for `CloudEventMapper` are called out as the highest-value tests in the repo.
2. `tests/Integration.E2E.Tests/` is empty. The plan calls for emulator-based end-to-end tests across connectors.
3. Six documentation files are referenced from READMEs and code comments but do not exist yet.

## 3. Scope

### 3.1 Test suites

| Suite | Location | Purpose |
|---|---|---|
| `Facade.Tests` | `functions/facade/tests/Facade.Tests/` | Unit tests for the facade connector, with snapshot tests for `CloudEventMapper`. |
| `Integration.E2E.Tests` | `tests/Integration.E2E.Tests/` | Cross-connector tests against emulators. |

### 3.2 Documentation

| Doc | Purpose |
|---|---|
| `docs/ARCHITECTURE.md` | Repo-level design rationale and connector anatomy. |
| `docs/CONNECTOR-CATALOG.md` | One-pager reference for each of the 13 connectors. |
| `docs/CONFIGURATION.md` | Config layers, integration YAML, expression language reference. |
| `docs/FACADE.md` | Facade route config, auth modes, CloudEvent mapping, response templates. |
| `docs/OPERATIONS.md` | Runbooks for dead letters, retries, monitoring, local debugging. |
| `docs/MIGRATION-FROM-NODEJS.md` | Mapping from the old Node.js repo to these .NET connectors. |

## 4. Sequencing

1. Implement `Facade.Tests`.
2. Implement `Integration.E2E.Tests` fixture harness and first scenarios.
3. Write the six Phase 6 documentation files.

Tests run against the committed code first; any bugs surfaced by tests are fixed before docs are written.

## 5. `Facade.Tests` design

### 5.1 Project setup

- New project: `functions/facade/tests/Facade.Tests/Facade.Tests.csproj`.
- Add to `IntegrationAzure.sln` under the existing `facade/tests` solution folder.
- References: `Facade.csproj`, plus the standard test package set (`xunit.v3`, `Shouldly`, `NSubstitute`, `Verify.Xunit`).

### 5.2 Test classes

| Class | Responsibility |
|---|---|
| `CloudEventMapperTests` | Snapshot the `MappedCloudEvent` output for representative mappings. |
| `RouteMatcherTests` | Route matching, method filtering, route constraints, first-match ordering. |
| `ResponseBuilderTests` | Status, headers, body templates, problem-details wrapping. |
| `RouteAuthenticatorTests` | Function key, API key, and HMAC modes with mocked `IConfiguration`. |
| `FacadeOptionsValidationTests` | Validation of common misconfigurations. |

### 5.3 Snapshot tests for `CloudEventMapper`

Use `Verify.Xunit` to record stable outputs for:

- Structured binding with all standard attributes populated.
- Binary binding (attributes flattened, data separate).
- Extension attributes evaluated from body, headers, route values, and ambient values.
- Default `time` when not provided.
- Missing required `id` throws `FacadeMappingException`.
- Data passthrough (`${$}`).

Snapshots are stored as `.verified.json` files next to the test source.

### 5.4 Out of scope for unit tests

AAD JWT validation, sink publishing, idempotency store, and schema registry are covered in the E2E suite, not mocked here.

## 6. `Integration.E2E.Tests` design

### 6.1 Project setup

- New project: `tests/Integration.E2E.Tests/Integration.E2E.Tests.csproj`.
- Add to `IntegrationAzure.sln` under the top-level `tests` folder.
- References: all connector projects, shared libraries, and emulator packages (`Testcontainers`, `Testcontainers.Azurite`, `Testcontainers.CosmosDb`, `WireMock.Net`).

### 6.2 Shared fixtures

| Fixture | Service | Use |
|---|---|---|
| `AzuriteFixture` | Azurite | Blob config containers, file staging for publish/delivery. |
| `ServiceBusEmulatorFixture` | Service Bus emulator | Queues/topics between connectors. |
| `CosmosDbEmulatorFixture` | Cosmos DB emulator | Idempotency and ledger records. |
| `SftpContainerFixture` | `atmoz/sftp` | SFTP ingress/egress for publish/sender/delivery. |
| `WireMockFixture` | WireMock | Downstream HTTP/API and webhook targets. |

Fixtures are xUnit collection fixtures so multiple test classes can share container lifetimes.

### 6.3 Test approach

Tests build connector configs in code and invoke connector functions directly, using a small test host where DI is required. This avoids needing Azure Functions Core Tools installed in CI.

### 6.4 First scenarios

1. **Facade ingress → Service Bus queue** — HTTP request hits `FacadeFunction`, is routed/mapped, and lands on a Service Bus queue; assert the queue message matches the expected CloudEvent shape.
2. **Subscription routing** — `SubscriptionFunction` routes a `PipelineEnvelope` to the correct downstream queue based on a `when/then` table.
3. **Publish → decompress → transform → delivery** — timer poll pulls a zip from SFTP, decompress extracts entries, transform reshapes JSON, and delivery writes back to SFTP.

## 7. Documentation design

All docs are plain markdown, matching the style of `README.md` and `CLAUDE.md`. No marketing language, no emoji, no section-banner comments.

### 7.1 `docs/ARCHITECTURE.md`

- Why 13 microservice connectors instead of one configurable function.
- How `shared/` projects are reused via `ProjectReference`.
- The config-driven composition model: `integrations/*.yaml` + Terraform.
- Message contracts (`PipelineEnvelope`, `BlobLocation`).
- Retry, dead-letter, and idempotency conventions.

### 7.2 `docs/CONNECTOR-CATALOG.md`

- Table of all 13 connectors with trigger, purpose, and README link.
- One short paragraph per connector describing its role in a pipeline.

### 7.3 `docs/CONFIGURATION.md`

- Config layers: appsettings, blob config, integration YAML, environment variables.
- Expression language: `$`, `$header`, `$route`, `$env`, `$ce`, `$now`, `$newGuid`, filters, fallbacks.
- JSON Schema validation and `schemaRef` resolution.
- Sample integration YAML walkthrough.

### 7.4 `docs/FACADE.md`

- Route matching with ASP.NET Core `TemplateMatcher`.
- Auth modes: none, function key, API key, HMAC, AAD JWT.
- CloudEvent mapping: structured vs binary binding, extension attributes.
- Response templating and status cases.
- Idempotency header behavior.
- Complete sample route config.

### 7.5 `docs/OPERATIONS.md`

- Running a connector locally with `func start`.
- Terraform plan/apply against environment compositions.
- Reading Application Insights logs and metrics.
- Dead-letter handling for Service Bus.
- Scaling and cost notes for Flex Consumption.

### 7.6 `docs/MIGRATION-FROM-NODEJS.md`

- Mapping from each Node.js generic function to the corresponding .NET connector.
- Known behavioral changes: native dead-lettering, non-blocking retries, W3C trace context.
- Configuration equivalents and gotchas.

## 8. Error handling and observability in tests

- Unit tests assert thrown `FacadeMappingException` for missing required CloudEvent attributes.
- E2E tests assert on dead-letter queue depth and retry counters for partial sink failures.
- Snapshot mismatches in `CloudEventMapperTests` act as an early-warning system for accidental mapping changes.

## 9. Acceptance criteria

- `dotnet build` succeeds with the new test projects.
- `dotnet test` runs `Facade.Tests` and `Integration.E2E.Tests` successfully.
- All six documentation files exist and are linked/referenced consistently.
- The connector-contract CI workflow still passes (no anatomy violations).
- No git commit or push is performed by Claude.

## 10. Decisions

- **Tests first, docs second.** Docs describe behavior that tests have already exercised.
- **Direct function invocation in E2E tests.** Faster and avoids a dependency on Azure Functions Core Tools in CI.
- **Snapshot testing for `CloudEventMapper`.** Provides the highest value for the smallest maintenance burden.
- **E2E fixtures are collection fixtures.** Allows multiple test classes to reuse running containers.
