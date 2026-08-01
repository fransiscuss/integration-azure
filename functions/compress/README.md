# compress

Zips the payload referenced by an inbound `PipelineEnvelope` and forwards the envelope to the
next stage of the pipeline. One zip in, one zip out, no integration-specific logic — entry and
output names come from config templates.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%INPUT_QUEUE%`, connection prefix `SERVICE_BUS_NAMESPACE`).
- **In**: `PipelineEnvelope` (v1) — reads `Source` as the payload to zip.
- **Out**: the same envelope with `Output` set to the zip's blob location, sent to
  `%Compress:OutputQueue%` with `MessageId = envelope.EventId` so native duplicate detection
  collapses retries.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| Service Bus queue (out) | forwarding target | duplicate detection on |
| Blob container | zip destination | private, no public access |
| Managed identity RBAC | least privilege | SB Data Receiver on the input queue, SB Data Sender on the output queue, Storage Blob Data Contributor on the output container |

## Configuration

All settings live under the `Compress` section (app settings `Compress__*`, or the integration
YAML's `settings:` block):

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `INPUT_QUEUE` | string | yes | — | Trigger queue (app setting) |
| `OutputQueue` | string | yes | — | Queue the updated envelope is forwarded to |
| `OutputContainer` | string | yes | — | Blob container for the zip |
| `OutputPathTemplate` | string | no | `{fileName}.zip` | Blob path template |
| `EntryNameTemplate` | string | no | `{fileName}` | Entry name inside the zip |

Templates accept the envelope's named-group captures (e.g. `{ts}`) plus `fileName` and
`fileNameWithoutExtension`. See `config/compress.sample.yaml`.

## Behaviour

- **Happy path**: download `Source` → zip with one entry named by `EntryNameTemplate` → upload
  to `OutputContainer` at `OutputPathTemplate` → forward envelope.
- **Malformed envelope** (body is not a valid `PipelineEnvelope`): dead-lettered with reason
  `InvalidEnvelope` — it can never succeed, so retrying is pointless.
- **Anything else** (blob/SB throttling, network): the exception propagates and the runtime
  abandons the message; the host retries up to `maxDeliveryCount`, then the broker
  dead-letters.
- Archives are deterministic: entry order and timestamps are fixed by
  `Integration.Connectors.Archive`, so the same input produces a byte-identical zip.

## Observability

- Span `compress` per message, tagged `integration.publisher`, `integration.interface`,
  `integration.file_name`. W3C trace context propagates via the Service Bus SDK.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.processing_duration_ms`.

## Local development

Run against the Service Bus emulator and Azurite (see `tests/Integration.E2E.Tests` for the
container setup), set `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`, `INPUT_QUEUE` and the
`Compress__*` settings in `local.settings.json`, then `func start`.

## Deploying

```hcl
module "compress" {
  source                            = "../../functions/compress/infra"
  resource_group_name               = azurerm_resource_group.integration.name
  location                          = azurerm_resource_group.integration.location
  function_app_plan_id              = module.platform.function_app_plan_id
  storage_account_name              = module.platform.storage_account_name
  storage_account_id                = module.platform.storage_account_id
  artifact_url                      = var.connector_artifacts["compress"]
  servicebus_namespace_id           = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  app_insights_connection_string    = module.platform.app_insights_connection_string
}
```
