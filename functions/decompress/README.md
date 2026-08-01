# decompress

Extracts the archive referenced by an inbound `PipelineEnvelope` and fans out one child
envelope per entry. Extraction is streamed through `Integration.Connectors.Archive`, so
zip-bomb guards (max entries, max uncompressed bytes, max compression ratio, path-traversal
rejection) apply to every archive without per-integration code.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%INPUT_QUEUE%`, connection prefix `SERVICE_BUS_NAMESPACE`).
- **In**: `PipelineEnvelope` (v1) — `Source` points at the archive blob.
- **Out**: one `PipelineEnvelope` per extracted entry, sent to `Decompress:Output:Queue` with
  `MessageId = "<parentEventId>:<entryName>"` (capped at the Service Bus 128-char MessageId
  limit by hashing long entry names) so native duplicate detection collapses retries.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| Service Bus queue (out) | one message per extracted entry | duplicate detection on |
| Blob container | extracted entries (temp working space) | private; lifecycle expiry recommended |
| Managed identity RBAC | least privilege | SB Data Receiver on the input queue, SB Data Sender on the output queue, Storage Blob Data Contributor on source and temp containers |

## Configuration

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `INPUT_QUEUE` | string | yes | — | Trigger queue (app setting) |
| `Decompress:Output:Container` | string | yes | — | Container for extracted entries |
| `Decompress:Output:PathPrefix` | string | no | `""` | Prepended to every entry path |
| `Decompress:Output:Queue` | string | yes | — | Queue receiving entry envelopes |
| `Decompress:Limits:MaxEntries` | int | no | 1000 | Zip-bomb guard |
| `Decompress:Limits:MaxUncompressedBytesPerEntry` | long | no | 500 MiB | Zip-bomb guard |
| `Decompress:Limits:MaxTotalUncompressedBytes` | long | no | 2 GiB | Zip-bomb guard |
| `Decompress:Limits:MaxCompressionRatio` | double | no | 100 | Zip-bomb guard |

Entries land at `{PathPrefix}{archiveName}/{entryName}` — the archive-name folder prevents two
archives with same-named entries from overwriting each other. See
`config/decompress.sample.yaml`.

## Behaviour

- **Happy path**: download archive → extract each entry to the temp container → publish one
  envelope per entry. Publishing happens only after the whole archive extracted cleanly, so
  downstream connectors never see entries of an archive that later proved corrupt.
- **Poison** (dead-lettered, never retried): malformed envelope (`MalformedEnvelope`), source
  blob missing (`SourceBlobNotFound`), corrupt or non-zip payload (`InvalidArchive`), zip-bomb
  guard violation (`ArchiveLimitExceeded`).
- **Transient** (throttling, network): the message is abandoned and the host redelivers up to
  `maxDeliveryCount`, then the broker dead-letters.

## Observability

- Span `decompress.process` per message, tagged with publisher/interface/file and
  `decompress.entries_extracted` or `decompress.dead_letter_reason`.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.requeued`,
  `messages.processing_duration_ms`.

## Local development

Run against the Service Bus emulator and Azurite (see `tests/Integration.E2E.Tests`), set
`SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`, `INPUT_QUEUE` and the `Decompress__*`
settings in `local.settings.json`, then `func start`.

## Deploying

```hcl
module "decompress" {
  source                               = "../../functions/decompress/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  storage_account_id                   = module.platform.storage_account_id
  artifact_url                         = var.connector_artifacts["decompress"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
