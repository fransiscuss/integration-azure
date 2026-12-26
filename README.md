# integration-azure

Reusable, config-driven Azure Function connectors for building file- and event-based
integrations, without writing integration-specific code per project.

Each connector under `functions/` is an independently deployable microservice — one folder,
one build artifact, one Terraform module declaring the infrastructure it needs. An
integration is composed by wiring existing connectors together in a YAML file under
`integrations/`; adding an integration never means adding code.

See `docs/ARCHITECTURE.md` for the full design rationale.

```mermaid
flowchart LR
  P[publish<br/>timer · SFTP poll] --> Q[(Service Bus)]
  F[facade<br/>HTTP · config routes] -->|CloudEvent| Q
  Q --> PRE[preprocessing<br/>decrypt] --> DEC[decompress] --> SUB[subscription<br/>route by config]
  SUB --> TR[transformation] --> CMP[compress] --> POST[postprocessing<br/>encrypt]
  POST --> DEL[delivery<br/>ordered SFTP]
  POST --> SEN[sender<br/>any-order SFTP]
  SUB --> API[apidelivery<br/>paged REST]
  SUB --> WH[webhookdelivery<br/>ordered webhook]
  SEQ[sequence] -.->|ordering gate| DEL
  Q -.-> LED[(ledger: received / ready)]
  POST -.-> LED
```

## Connector catalog

| Connector | Trigger | Purpose |
|---|---|---|
| [`publish`](functions/publish/README.md) | Timer | Poll an SFTP server, fan files out to blob storage, archive or delete on success |
| [`preprocessing`](functions/preprocessing/README.md) | Service Bus queue | PGP-decrypt an inbound payload when required |
| [`subscription`](functions/subscription/README.md) | Service Bus queue | Route an inbound event to the correct downstream connector based on config |
| [`decompress`](functions/decompress/README.md) | Service Bus queue | Extract an archive and forward each entry |
| [`transformation`](functions/transformation/README.md) | Service Bus queue | Transform a payload from one shape/format to another |
| [`compress`](functions/compress/README.md) | Service Bus queue | Zip an output payload |
| [`postprocessing`](functions/postprocessing/README.md) | Service Bus queue | PGP-encrypt an output payload |
| [`delivery`](functions/delivery/README.md) | Service Bus queue | Sequenced SFTP delivery, strictly ordered |
| [`sender`](functions/sender/README.md) | Service Bus queue | Unsequenced SFTP delivery with flag files and atomic upload |
| [`sequence`](functions/sequence/README.md) | Service Bus queue | Ordering gate between sequenced deliveries |
| [`apidelivery`](functions/apidelivery/README.md) | Durable (HTTP start + orchestrator) | Paged delivery of records to a downstream REST API |
| [`webhookdelivery`](functions/webhookdelivery/README.md) | Service Bus queue | Deliver JSON payloads to a webhook in order |
| [`facade`](functions/facade/README.md) | HTTP | Config-driven JSON API ingress → CloudEvent → Event Grid / Service Bus |

## Repository layout

```
shared/          libraries every connector references via ProjectReference (no NuGet feed)
functions/       one connector per folder — code, README, manifest, config schema, Terraform
integrations/    one YAML file per integration, composing connectors into a pipeline
infra/terraform/ platform module, generic connector deployment module, per-env composition
infra/bicep/     minimal Bicep parity sample
tests/           cross-connector end-to-end tests (unit tests live inside each connector)
docs/            architecture, connector catalog, configuration reference, operations
```

## What a run looks like

An integration is one YAML file. The sample in this repo:

```yaml
name: sample-facade
publisher: sample
subscriber: platform
env:
  - dev
flow:
  - connector: facade
```

Start the connector and post a configured route:

```bash
cd functions/facade
func start
# in another shell, with the route defined in the facade config:
curl -sS -X POST http://localhost:7071/api/<configured-route> \
  -H 'content-type: application/json' \
  -H 'Idempotency-Key: demo-001' \
  -d '{"orderId":"A-1001"}'
```

What this demonstrates (the facade idempotency store lives in
`functions/facade/Idempotency/`, the ledger in `shared/Integration.Core/Ledger/`, and each
connector has its own test project under `functions/<connector>/tests/`):

- the request is validated against the route's schema before anything is published;
- the same `Idempotency-Key` submitted twice does not produce a second delivery;
- the payload leaves as a CloudEvent on the configured channel, so a downstream
  connector can be attached without touching this function;
- the item is visible in the ledger with a status you can look up later.

The other integrations follow the same shape: swap `sftp → transform -> file` for
`http → transform → webhook`, and only the YAML changes.

## Prerequisites

| Tool | Why |
|---|---|
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | build/test — pinned in `global.json` |
| [Azure Functions Core Tools v4](https://learn.microsoft.com/azure/azure-functions/functions-run-local) | run a connector locally: `npm i -g azure-functions-core-tools@4 --unsafe-perm true` |
| [Terraform](https://developer.hashicorp.com/terraform/install) ≥ 1.9 | `infra/terraform` |
| Docker | Testcontainers-based integration tests |

## Getting started

```bash
dotnet build
dotnet test

cd functions/facade
func start
```

See `docs/AUTHORING-A-CONNECTOR.md` before adding a new connector. Configuration
layers, the integration YAML and the operational model are described in
`docs/HANDOFF.md`; each connector's own `functions/<connector>/README.md` documents the
settings it accepts.

## License

MIT — see [LICENSE](LICENSE).

Discussions: [GitHub Discussions](https://github.com/fransiscuss/integration-azure/discussions) · Writing: [fransiscuss.com](https://fransiscuss.com) · Case study: [Config-driven Azure integration platform](https://fransiscuss.com/case-studies/azure-integration-platform/)
