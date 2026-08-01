# transformation

Transforms the payload referenced by an inbound `PipelineEnvelope` using a named transformer
from the shared `Integration.Transform` registry (`CsvToJson`, `JsonToJson`, `Xslt`, `Http`),
then forwards the envelope to the next stage. Transformer selection, inputs, output naming
and routing all come from the connector-instance config blob the envelope points at — this
replaces the source repo's private, un-vendored transformation package with named,
config-driven transformers.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%Transformation:InputQueue%`, connection prefix
  `SERVICE_BUS_NAMESPACE`), explicit settlement (`AutoCompleteMessages = false`).
- **In**: `PipelineEnvelope` (v1). `ConfigBlobUri` points at the instance config (see
  `config/transformation.sample.yaml`).
- **Out**: the envelope with `Output` set to the transformed blob, sent to the instance
  config's `output.queue` with `MessageId = envelope.EventId` for native duplicate detection.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| Service Bus queue (out) | forwarding target | one per instance config; duplicate detection on |
| Blob containers | input payloads, transformed output, instance config blobs | private, no public access |
| Managed identity RBAC | least privilege | SB Data Receiver/Sender, Storage Blob Data Reader + Contributor scoped to the composed containers |

## Configuration

The instance config blob (`ConfigBlobUri`) is the whole configuration surface:

| Name | Type | Required | Description |
|---|---|---|---|
| `transformer.name` | string | yes | Registered transformer: `CsvToJson`, `JsonToJson`, `Xslt`, `Http` |
| `transformer.settings` | map | no | Passed verbatim to the transformer (`map.*` for JsonToJson, `endpoint` for Http, …) |
| `inputs` | string[] | no | Path templates resolved against the envelope's source container, concatenated in order. Empty = just the envelope source |
| `output.container` | string | yes | Destination container |
| `output.accountUri` | string | no | Defaults to the envelope's source account |
| `output.pathTemplate` | string | yes | Expression template (below) |
| `output.queue` | string | yes | Queue the updated envelope is forwarded to |

Templates use the shared expression language against the envelope metadata:
`${$.publisher}`, `${$.interface}`, `${$.subscriber}`, `${$.fileName}`, `${$.source.path}`,
`${$.tokens.<name>}` (named-group captures from the originating filename), plus `??`
fallbacks and pipes.

## Behaviour

- **Happy path**: resolve instance config → resolve transformer by name (before any I/O, so
  an unknown name dead-letters cheaply) → download + concatenate inputs → transform → upload
  → forward.
- **Poison** (dead-lettered): malformed envelope (`InvalidEnvelope`), unusable instance
  config (`InvalidConfiguration`), unknown transformer (`UnknownTransformer`), missing input
  blob (`InputNotFound`), corrupt payload or failed transform (`TransformFailed`).
- **Transient** (throttling, network): abandoned for host redelivery up to
  `maxDeliveryCount`, then broker dead-letter.

## Observability

- Span `transformation.process` per message, tagged with publisher/interface/file.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.requeued`.

## Local development

Run against the Service Bus emulator and Azurite (see `tests/Integration.E2E.Tests`), set
`SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace` and `Transformation__InputQueue` in
`local.settings.json`, upload an instance config blob shaped like
`config/transformation.sample.yaml`, then `func start`.

## Deploying

```hcl
module "transformation" {
  source                               = "../../functions/transformation/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  storage_account_id                   = module.platform.storage_account_id
  artifact_url                         = var.connector_artifacts["transformation"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
