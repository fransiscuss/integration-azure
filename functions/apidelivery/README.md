# apidelivery

Paged delivery of records to a downstream REST API, as a Durable Functions orchestration.
Generalised from the source repo's single-ERP delivery function: endpoint, auth mode, page
size, success/terminal status codes and the retry policy are all configuration, so the same
artifact serves any record-posting API.

## Trigger & bindings

- **Trigger**: HTTP `POST /deliveries` (function key), body = `PipelineEnvelope` (v1). The
  payload (`Output` when set, else `Source`) must be a JSON array of records.
- **Orchestration**: `ApiDeliveryOrchestrator` — mark `DeliveryInProgress` → count records →
  POST each page in order → mark `Delivered`, or `Failed` with the offending status.
- **Out**: none — status flows through the ledger and the orchestration's custom status
  (`/runtime/webhooks/durabletask/instances/{instanceId}`).

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Function storage account | Durable Task hub state (`AzureWebJobsStorage`) | queues, tables and blobs enabled |
| Cosmos container | status ledger | partition key `/interface` |
| Target REST API | page POSTs | endpoint + auth via config; credentials via Key Vault references |
| Managed identity RBAC | least privilege | Cosmos data role on the ledger container, Storage Blob/Queue/Table Data Contributor on the function storage account, Key Vault Secrets User |

## Configuration

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `ApiDelivery:Endpoint` / `PagePath` | string | yes | `/records` | Target API base URL + page path |
| `ApiDelivery:Auth:Mode` | enum | no | `None` | `None` / `ApiKey` / `Hmac` / `AadClientCredentials` |
| `ApiDelivery:Auth:*` | — | per mode | — | `ApiKeyValue`, `HmacSecret`, or `TokenScope` |
| `ApiDelivery:Headers` | map | no | — | Extra headers on every page POST |
| `ApiDelivery:PageSize` | int | no | 500 | Records per POST |
| `ApiDelivery:SuccessStatusCodes` | int[] | no | `[200,201,202,204]` | Codes treated as delivered |
| `ApiDelivery:TerminalStatusCodes` | int[] | no | 4xx set | Fail immediately without spending retries |
| `ApiDelivery:Retry:*` | — | no | 3 × 5s ×2 | Durable retry policy for every activity |

See `config/apidelivery.sample.yaml`.

## Behaviour

- **Idempotent start**: the orchestration instance id is deterministic
  (`apidelivery:{publisher}:{interface}:{fileName}`). A repeated POST for the same file
  returns `202` with `alreadyRunning: true` and the existing status — never a second
  delivery.
- **Page loop**: pages POST strictly in order. A page returning a terminal status code marks
  the ledger `Failed` and ends the orchestration; other non-success codes consume the
  configured retry policy first.
- **Replay safety**: activities may run more than once; page POSTs rely on the target API's
  idempotency contract, ledger updates on ETag optimistic concurrency.

## Observability

- Orchestration spans come from the Durable Task framework; ledger transitions and page
  outcomes are visible via the `apidelivery` meter (`messages.processed`,
  `messages.dead_lettered`) and the orchestration custom status
  (`{ totalRecords, totalPages }` → `{ delivered }` or `{ failed, page, statusCode }`).

## Local development

Requires Azurite for the task hub (`AzureWebJobsStorage=UseDevelopmentStorage=true`) and the
Cosmos emulator. Set `COSMOSDB_ENDPOINT` and the `ApiDelivery__*` settings in
`local.settings.json`, then `func start` and:

```bash
curl -X POST http://localhost:7071/api/deliveries \
  -H 'x-functions-key: <key>' -H 'content-type: application/json' \
  -d '{"eventId":"e1","publisher":"partner-a","interfaceName":"gl","source":{"accountUri":"...","container":"out","path":"f.json"}}'
```

## Deploying

```hcl
module "apidelivery" {
  source                               = "../../functions/apidelivery/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  storage_account_id                   = module.platform.storage_account_id
  artifact_url                         = var.connector_artifacts["apidelivery"]
  cosmos_account_name                  = module.platform.cosmos_account_name
  cosmos_endpoint                      = module.platform.cosmos_endpoint
  key_vault_id                         = module.platform.key_vault_id
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
