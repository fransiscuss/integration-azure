# sender

Unsequenced SFTP delivery. Streams the payload referenced by an inbound `PipelineEnvelope`
to the configured remote directory with an atomic temp-name rename, drops an optional flag
file, optionally publishes a completion event to Event Grid, and marks the pipeline ledger
`Delivered`. For strictly ordered delivery use `delivery` instead.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%INPUT_QUEUE%`, connection prefix `SERVICE_BUS_NAMESPACE`),
  explicit settlement (`AutoCompleteMessages = false`).
- **In**: `PipelineEnvelope` (v1) — uploads `Output` when set, otherwise `Source`.
- **Out**: none — terminal connector.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| SFTP endpoint | delivery target | credentials via Key Vault references |
| Cosmos container | duplicate check + status | partition key `/interface` |
| Event Grid topic | completion notification | optional, only when `EventGrid` is configured |
| Managed identity RBAC | least privilege | SB Data Receiver on the input queue, Cosmos data role on the ledger container, Storage Blob Data Reader on payload containers, Event Grid Data Sender on the topic |

## Configuration

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `INPUT_QUEUE` | string | yes | — | Trigger queue (app setting) |
| `Sender:Sftp:Host` / `Port` / `Username` | — | yes | 22 | SFTP endpoint |
| `Sender:Sftp:Password` / `PrivateKey` | string | one of | — | Exactly one; Key Vault reference in deployed environments |
| `Sender:Sftp:Passphrase` | string | no | — | Only valid alongside `PrivateKey` |
| `Sender:RemoteDirectory` | string | yes | — | Upload target directory |
| `Sender:FileNameTemplate` | string | no | `{fileName}` | Remote file name; envelope tokens + `fileName`/`fileNameWithoutExtension` |
| `Sender:FlagFile:Enabled` / `Suffix` | — | no | `false` / `.flg` | Flag file written after upload completes |
| `Sender:EventGrid:*` | — | no | — | Completion notification; omit the section to disable |

See `config/sender.sample.yaml`.

## Behaviour

- **Happy path**: duplicate-check the ledger → stream-upload with atomic rename → flag file
  → optional Event Grid publish → ledger `Delivered`. The ledger update is last, so a crash
  anywhere earlier is recovered by redelivery and a repeated upload is idempotent
  (deterministic name, overwrite).
- **Duplicate**: ledger already `Delivered` → complete without re-uploading.
- **Poison** (dead-lettered): malformed envelope (`InvalidEnvelope`), missing source blob or
  a permanent SFTP failure (`UploadFailed`).
- **Transient** (SFTP/blob/Event Grid/Cosmos throttling, network): abandoned for host
  redelivery up to `maxDeliveryCount`, then broker dead-letter.

## Observability

- Span `sender.process` per message, tagged with publisher/interface/file.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.requeued`.

## Local development

Run against the Service Bus emulator, Azurite, the Cosmos emulator and `atmoz/sftp` (see
`tests/Integration.E2E.Tests`), set `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`,
`COSMOSDB_ENDPOINT`, `INPUT_QUEUE` and the `Sender__*` settings in `local.settings.json`,
then `func start`.

## Deploying

```hcl
module "sender" {
  source                               = "../../functions/sender/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  artifact_url                         = var.connector_artifacts["sender"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = module.platform.cosmos_account_name
  cosmos_endpoint                      = module.platform.cosmos_endpoint
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
