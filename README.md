# integration-azure

Reusable, config-driven Azure Function connectors for building file- and event-based
integrations, without writing integration-specific code per project.

Each connector under `functions/` is an independently deployable microservice — one folder,
one build artifact, one Terraform module declaring the infrastructure it needs. An
integration is composed by wiring existing connectors together in a YAML file under
`integrations/`; adding an integration never means adding code.

See `docs/ARCHITECTURE.md` for the full design rationale.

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

See `docs/AUTHORING-A-CONNECTOR.md` before adding a new connector, and
`docs/CONFIGURATION.md` for how the config layers and the integration YAML fit together.

## License

MIT — see [LICENSE](LICENSE).

Discussions: [GitHub Discussions](https://github.com/fransiscuss/integration-azure/discussions) · Writing: [fransiscuss.com](https://fransiscuss.com)
