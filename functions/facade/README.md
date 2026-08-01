# facade

Config-driven JSON API ingress. A single HTTP trigger serves every configured endpoint:
route matching, authentication, JSON Schema validation, CloudEvent mapping, and publishing
to Event Grid and/or Service Bus are all driven by `config/routes.yaml` (or the deployed
equivalent) — adding an endpoint is a config change, not a code change.

This is the one connector in the catalog with no equivalent in the source Node.js
repository — every other connector reacts to a file already in blob storage; `facade` is how
a partner system gets an event in.

## Trigger & bindings

- **Trigger**: HTTP, catch-all route `{*path}`, `authLevel: anonymous`. The trigger itself is
  open — every route's `auth` block in the config decides whether a specific request is
  allowed, since Azure Functions binds routes at compile time and this connector needs a
  runtime-configurable route table.
- **In**: the raw HTTP request (any JSON body, matched against the configured route table by
  method + path template, e.g. `orders/{orgId:guid}/created`).
- **Out**: a CloudEvent v1.0 published to one or more sinks — Event Grid (as a native
  CloudEvent) and/or a Service Bus queue/topic (structured, as the message body; or binary,
  with CloudEvent attributes projected onto `ApplicationProperties`).

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Blob container | route table + JSON Schemas | private, no public access; holds `routes.yaml` and every file referenced by `validation.schemaRef` |
| Cosmos container | idempotency store | partition key `/id`, per-item TTL (set from `defaults.idempotency.ttl` at write time) |
| Event Grid topic(s) | CloudEvent sink | one per distinct `sinks[].endpoint` across all routes; endpoint is config, not infra-fixed |
| Service Bus queue(s)/topic(s) | CloudEvent sink | one per distinct `sinks[].queueOrTopic`; duplicate detection recommended since sinks set a deterministic `MessageId` |
| Managed identity RBAC | least privilege | Storage Blob Data Reader on the config container, Cosmos SQL data role on the idempotency container, Event Grid Data Sender on each sink topic, Service Bus Data Sender on each sink queue/topic |
| App Insights / Log Analytics | telemetry | connection string via app setting |
| (optional) API Management / Front Door | WAF, quotas, developer portal | if the facade is not exposed directly |

## Configuration

### App settings

| Setting | Required | Description |
|---|---|---|
| `CONFIG_STORAGE_ACCOUNT_ENDPOINT` | yes | Blob endpoint holding the route table and schemas |
| `CONFIG_CONTAINER` | no (default `facade-config`) | Container name within that account |
| `CONFIG_NAME` | no (default `routes.yaml`) | Blob name of the route table |
| `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace` | yes | Managed-identity Service Bus binding |
| `COSMOSDB_ENDPOINT` | yes | Cosmos account endpoint |
| `COSMOSDB_DATABASE` | no (default `integration`) | Database holding the idempotency container |
| `COSMOSDB_IDEMPOTENCY_CONTAINER` | no (default `idempotency`) | Container for `Idempotency-Key` dedupe |
| any `secretSettingName` referenced by a route's `auth` block | yes, if used | Key Vault reference holding that route's function key / API key / HMAC secret |

### Route table (`routes.yaml`)

Full field reference: `config/facade.schema.json`. Worked example: `config/facade.sample.yaml`.
Top level:

```yaml
basePath: api/v1
defaults:
  maxBodyBytes: 262144
  requireContentType: application/json
  idempotency: { header: Idempotency-Key, ttl: 24:00:00 }
routes:
  - id: order-created
    route: "orders/{orgId:guid}/created"
    methods: [POST]
    auth: { mode: aadJwt, issuer: "...", audience: "...", requiredScopes: [events.publish] }
    validation: { schemaRef: payloads/order-created.v1.json }
    cloudEvent: { type: "com.acme.order.created.v1", source: "/acme/orders/${$route['orgId']}", id: "${$.orderId ?? $newGuid}", data: "${$}" }
    sinks:
      - kind: eventgrid
        endpoint: "${$env['EVENTGRID_TOPIC_ENDPOINT']}"
    response:
      onSuccess: { status: 202, body: { status: accepted, eventId: "${$ce.id}" } }
```

Expression grammar (`${...}`) is documented in `docs/FACADE.md`.

## Behaviour

- **Happy path**: match route → enforce body size/content-type → authenticate → (if
  `Idempotency-Key` present) check and record → validate against `validation.schemaRef` if
  set → map to a CloudEvent → publish to every configured sink → render `response.onSuccess`.
- **No route matches**: `404`.
- **Body too large / wrong content type**: `413` / `415`, before authentication runs.
- **Auth failure**: `response.onAuthError` (default `401`, RFC 9457 problem details).
- **Invalid JSON body**: `response.onValidationError`.
- **Schema validation failure**: `response.onValidationError`, with each violated instance
  path listed in the `detail` field.
- **Replayed `Idempotency-Key`**: `response.onIdempotentReplay` — the event is *not*
  re-published.
- **Required CloudEvent attribute unresolvable** (e.g. `${$.orderId}` when `orderId` is
  absent and there is no `??` fallback): `response.onValidationError` naming the attribute
  and the expression — never a silent empty value.
- **Sink publish failure**: with `onPartialFailure: fail` (default), any failed sink fails
  the whole request (`response.onSinkError`, default `503` + `Retry-After`). With `accept`,
  the request still succeeds if at least one sink accepted the event.
- Nothing in this connector ever writes to the pipeline ledger — that starts downstream, in
  `subscription`, once the event reaches a queue.

## Observability

- Span `facade.request` per call, tagged `facade.route_id`.
- Counters `messages.processed`, `messages.dead_lettered` (sink failures), histogram
  `messages.processing_duration_ms` — all under the `IntegrationAzure.facade` meter.
- W3C trace context propagates automatically through the Event Grid/Service Bus SDK calls.

## Local development

```bash
cd functions/facade
func start
```

Requires `local.settings.json` (not committed) with the app settings above pointed at
Azurite / the Service Bus emulator / the Cosmos emulator, and a `routes.yaml` uploaded to
the local Azurite config container.

## Deploying

```hcl
module "facade" {
  source    = "../../infra/terraform/modules/connector-app"
  name      = "facade"
  role      = "facade"
  artifact  = var.connector_artifacts["facade"]
  platform  = module.platform
  app_settings = {
    CONFIG_STORAGE_ACCOUNT_ENDPOINT = module.platform.config_storage_endpoint
    COSMOSDB_ENDPOINT               = module.platform.cosmos_endpoint
  }
}
```

See `functions/facade/infra/` for the connector's own resource declarations (Event Grid
topics and Service Bus queues are provisioned per integration, not by this module, since
they depend on which routes exist).
