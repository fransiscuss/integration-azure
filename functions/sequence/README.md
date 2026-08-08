# sequence

Ordering gate between sequenced deliveries. An envelope may pass to the next stage only when
it is the oldest non-terminal ledger record for its interface — i.e. every predecessor has
reached `Delivered` or `Failed`. Held messages wait as broker-side scheduled copies on the
input queue; the current message always completes, so the wait never holds a Service Bus
lock (the source repo's blocking `retryDelay()` did).

## Trigger & bindings

- **Trigger**: Service Bus queue (`%INPUT_QUEUE%`, connection prefix `SERVICE_BUS_NAMESPACE`),
  explicit settlement (`AutoCompleteMessages = false`).
- **In**: `PipelineEnvelope` (v1).
- **Out**: the unchanged envelope on `Sequence:OutputQueue` when released, with
  `MessageId = envelope.EventId`.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source + scheduled requeue target | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| Service Bus queue (out) | release target | duplicate detection on |
| Cosmos container | ordering ledger | partition key `/interface`, composite index `(interface, fileTimestamp)` |
| Managed identity RBAC | least privilege | SB Data Receiver on input, SB Data Sender on both queues, Cosmos data role on the ledger container |

## Configuration

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `INPUT_QUEUE` | string | yes | — | Trigger queue (app setting) |
| `Sequence:OutputQueue` | string | yes | — | Release target |
| `Sequence:RetryDelay` | timespan | no | `00:00:30` | Wait before a held message's scheduled copy is redelivered |

See `config/sequence.sample.yaml`.

## Behaviour

- **Release**: the envelope's record is the oldest non-terminal one for its interface (or is
  already terminal — a redelivery of released work) → forwarded downstream, complete.
- **Hold**: an earlier record is still pending → a delayed copy is scheduled
  (`MessageId = "{eventId}:r{deliveryCount}"`, avoiding a duplicate-detection collision with
  the just-completed original), current message completes.
- **Poison** (dead-lettered): malformed envelope (`InvalidEnvelope`), no ledger record
  (`LedgerRecordMissing`).
- **Transient** (Cosmos/Service Bus throttling): abandoned for host redelivery up to
  `maxDeliveryCount`, then broker dead-letter.

## Observability

- Span `sequence.gate` per message, tagged with publisher/interface/file.
- Metrics: `messages.processed` (releases), `messages.requeued` (holds — the queue-depth
  signal for out-of-order arrivals), `messages.dead_lettered`.

## Local development

Run against the Service Bus emulator and the Cosmos emulator (see
`tests/Integration.E2E.Tests`), set `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`,
`COSMOSDB_ENDPOINT`, `INPUT_QUEUE` and `Sequence__OutputQueue` in `local.settings.json`,
then `func start`.

## Deploying

```hcl
module "sequence" {
  source                               = "../../functions/sequence/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  artifact_url                         = var.connector_artifacts["sequence"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = module.platform.cosmos_account_name
  cosmos_endpoint                      = module.platform.cosmos_endpoint
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
