# subscription

The pipeline router. Parses the blob-created event subject with a named-group regex from
config, upserts the pipeline ledger, and dispatches the envelope to the correct downstream
queue using a declarative `when`/`then`/`otherwise` branch table — the replacement for the
source repo's positional subject parsing (`subject[4].split("-")[1]`) and its if/else
routing chain.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%INPUT_QUEUE_NAME%`, connection prefix
  `SERVICE_BUS_NAMESPACE`).
- **In**: `PipelineEnvelope` (v1). The subject is rebuilt from the envelope's `Source` in the
  canonical Event Grid shape before matching, so the configured pattern always sees
  `/blobServices/default/containers/<container>/blobs/<path>`.
- **Out**: the envelope with parsed `Publisher`/`InterfaceName`/`FileNameTokens` applied,
  sent to whichever queue the branch table selects (`MessageId = envelope.EventId`).

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| Service Bus queues (out) | one per routing target | resolved from app settings named by `routes[].then` |
| Cosmos container | status ledger | partition key `/interface`, TTL on terminal states |
| Blob container | routing config (layer 4) | private |
| Managed identity RBAC | least privilege | SB Data Receiver on input, SB Data Sender on each named output queue, Cosmos SQL data role on the ledger container, Storage Blob Data Reader on the config container |

## Configuration

| Name | Type | Required | Description |
|---|---|---|---|
| `INPUT_QUEUE_NAME` | string | yes | Trigger queue (app setting) |
| `Subscription:SubjectPattern` | regex | yes | Named-group regex; must capture `container`, `publisher`, `interface`, `file`. Other named groups become `FileNameTokens` |
| `Subscription:Routes` | list | yes | Ordered `when`/`then` entries; first match wins, an entry without `when` is the `otherwise` fallback |
| `Subscription:Subscribers` | map | no | Free-form per-subscriber instance config, flattened into the predicate context |

The `when` grammar is deliberately tiny: `path != null`, `path == null`, `path == 'literal'`,
evaluated against the subscriber's instance config merged with the subject's named groups
(groups win collisions). `then` is an app-setting **name** — the actual queue name is
resolved from configuration at dispatch time, so queue topology stays a deployment concern.
See `config/subscription.sample.yaml`.

## Behaviour

- **Happy path**: parse subject → build predicate context → evaluate branch table → upsert
  ledger (`Received`, id `{publisher}:{interface}:{file}`) → dispatch. The ledger write comes
  before dispatch deliberately: a crash between the two is recovered on redelivery, where an
  existing record means "resume", not "duplicate".
- **Poison** (dead-lettered): malformed envelope (`InvalidEnvelope`), subject doesn't match
  the pattern (`UnparseableSubject`), subscriber named but absent from `subscribers:`
  (`UnknownSubscriber`), no route matched and no `otherwise` (`NoRoute`), route points at an
  unconfigured app setting (`RouteNotConfigured`).
- **Transient** (Cosmos/Service Bus throttling): abandoned for host redelivery up to
  `maxDeliveryCount`, then broker dead-letter.

## Observability

- Span `subscription.route` per message, tagged with publisher/interface/file and
  `subscription.queue` on dispatch.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.requeued`.

## Local development

Run against the Service Bus emulator, Azurite and the Cosmos emulator (see
`tests/Integration.E2E.Tests`), set `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`,
`INPUT_QUEUE_NAME`, `COSMOSDB_ENDPOINT` and the `Subscription__*` settings in
`local.settings.json`, then `func start`.

## Deploying

```hcl
module "subscription" {
  source                               = "../../functions/subscription/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  storage_account_id                   = module.platform.storage_account_id
  artifact_url                         = var.connector_artifacts["subscription"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = module.platform.cosmos_account_name
  cosmos_database_name                 = module.platform.cosmos_database_name
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
