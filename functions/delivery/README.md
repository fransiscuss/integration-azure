# delivery

Sequenced SFTP delivery — files for an interface are delivered strictly in order. A file is
only uploaded when the ledger says it is `Ready` **and** it is the oldest pending record for
its interface; otherwise a delayed copy is scheduled on the input queue and the current
message completes, so the wait never holds a Service Bus lock (the source repo slept
in-process instead). For unordered delivery use `sender`.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%INPUT_QUEUE%`, connection prefix `SERVICE_BUS_NAMESPACE`),
  explicit settlement (`AutoCompleteMessages = false`).
- **In**: `PipelineEnvelope` (v1) — uploads `Output` when set, otherwise `Source`.
- **Out**: none — terminal connector. Requeues are scheduled copies on its own input queue.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source + scheduled requeue target | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| SFTP endpoint | delivery target | credentials via Key Vault references |
| Cosmos container | sequencing ledger | partition key `/interface`, composite index `(interface, fileTimestamp)` |
| Managed identity RBAC | least privilege | SB Data Receiver **and** Sender on the input queue, Cosmos data role on the ledger container, Storage Blob Data Reader on payload containers, Key Vault Secrets User |

## Configuration

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `INPUT_QUEUE` | string | yes | — | Trigger queue (app setting) |
| `Delivery:Sftp:Host` / `Port` / `Username` | — | yes | 22 | SFTP endpoint |
| `Delivery:Sftp:Password` / `PrivateKey` | string | one of | — | Exactly one; Key Vault reference in deployed environments |
| `Delivery:Sftp:Passphrase` | string | no | — | Only valid alongside `PrivateKey` |
| `Delivery:RemoteDirectory` | string | yes | — | Upload target directory |
| `Delivery:FileNameTemplate` | string | no | `{fileName}` | Remote file name; envelope tokens + `fileName`/`fileNameWithoutExtension` |
| `Delivery:FlagFile:Enabled` / `Suffix` | — | no | `false` / `.flg` | Flag file written after upload completes |
| `Delivery:RetryDelay` | timespan | no | `00:00:30` | Wait before a not-yet-releasable message's scheduled copy is redelivered |

See `config/delivery.sample.yaml`.

## Behaviour

- **Happy path**: ledger record is `Ready` and is the oldest pending for the interface →
  stream-upload with atomic rename → flag file → ledger `Delivered` → complete.
- **Not this file's turn** (not `Ready`, or an older record is still pending): a copy is
  scheduled `RetryDelay` out on the input queue (`MessageId = "{eventId}:r{deliveryCount}"`,
  avoiding a duplicate-detection collision with the just-completed original) and the current
  message completes.
- **Duplicate**: ledger already `Delivered` → complete without re-uploading.
- **Poison** (dead-lettered): malformed envelope (`InvalidEnvelope`), no ledger record
  (`LedgerRecordMissing`), permanent SFTP failure (`UploadFailed`).
- **Transient**: abandoned for host redelivery up to `maxDeliveryCount`, then broker
  dead-letter.

## Observability

- Span `delivery.process` per message, tagged with publisher/interface/file.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.requeued` — the requeued
  count doubles as the "waiting for its turn" signal.

## Local development

Run against the Service Bus emulator, Azurite, the Cosmos emulator and `atmoz/sftp` (see
`tests/Integration.E2E.Tests`), set `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`,
`COSMOSDB_ENDPOINT`, `INPUT_QUEUE` and the `Delivery__*` settings in `local.settings.json`,
then `func start`.

## Deploying

```hcl
module "delivery" {
  source                               = "../../functions/delivery/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  artifact_url                         = var.connector_artifacts["delivery"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = module.platform.cosmos_account_name
  cosmos_endpoint                      = module.platform.cosmos_endpoint
  key_vault_id                         = module.platform.key_vault_id
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
