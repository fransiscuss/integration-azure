# webhookdelivery

Delivers JSON payloads to a configured webhook, in order. A JSON array payload is split into
parts posted one batch at a time; posting stops at the first failure so a later part never
overtakes an earlier one. Endpoint, headers, auth mode (none / API key / HMAC / AAD client
credentials), batch size and success codes all come from config — the source repo's
Teams-specific function is one sample config of this connector.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%INPUT_QUEUE%`, connection prefix `SERVICE_BUS_NAMESPACE`),
  explicit settlement (`AutoCompleteMessages = false`).
- **In**: `PipelineEnvelope` (v1) — posts `Output` when set, otherwise `Source`.
- **Out**: none — terminal connector.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| Outbound HTTPS | webhook target | endpoint + credentials via Key Vault references |
| Cosmos container | duplicate check + status | partition key `/interface` |
| Managed identity RBAC | least privilege | SB Data Receiver on the input queue, Cosmos data role on the ledger container, Storage Blob Data Reader on payload containers, Key Vault Secrets User |

## Configuration

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `INPUT_QUEUE` | string | yes | — | Trigger queue (app setting) |
| `WebhookDelivery:Endpoint` | string | yes | — | Webhook URL |
| `WebhookDelivery:Auth:Mode` | enum | no | `None` | `None` / `ApiKey` / `Hmac` / `AadClientCredentials` |
| `WebhookDelivery:Auth:*` | — | per mode | — | `ApiKeyValue`, `HmacSecret`, or `TokenScope` |
| `WebhookDelivery:Headers` | map | no | — | Extra headers on every POST |
| `WebhookDelivery:SuccessStatusCodes` | int[] | no | `[200,201,202,204]` | Codes treated as delivered |
| `WebhookDelivery:BatchSize` | int | no | 1 | Parts per POST |
| `WebhookDelivery:WrapProperty` | string | no | — | Post each part as `{ "<name>": "<part as text>" }` |

See `config/webhookdelivery.sample.yaml`.

## Behaviour

- **Happy path**: duplicate-check the ledger → download payload → post each part/batch in
  order → ledger `Delivered` → complete.
- **Duplicate**: ledger already `Delivered` → complete without posting.
- **Poison** (dead-lettered): malformed envelope (`InvalidEnvelope`), unreadable or null
  payload (`SourceReadFailed` / `EmptyPayload`), webhook answered with a non-success 4xx
  (`WebhookRejected`).
- **Retry**: 429/5xx responses and transient network failures → abandoned for host
  redelivery up to `maxDeliveryCount`, then broker dead-letter.

## Observability

- Span `webhookdelivery.process` per message, tagged with publisher/interface/file.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.requeued`.

## Local development

Run against the Service Bus emulator, Azurite, the Cosmos emulator and a WireMock webhook
(see `tests/Integration.E2E.Tests`), set `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`,
`COSMOSDB_ENDPOINT`, `INPUT_QUEUE` and the `WebhookDelivery__*` settings in
`local.settings.json`, then `func start`.

## Deploying

```hcl
module "webhookdelivery" {
  source                               = "../../functions/webhookdelivery/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  artifact_url                         = var.connector_artifacts["webhookdelivery"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = module.platform.cosmos_account_name
  cosmos_endpoint                      = module.platform.cosmos_endpoint
  key_vault_id                         = module.platform.key_vault_id
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
