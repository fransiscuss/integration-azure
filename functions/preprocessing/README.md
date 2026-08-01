# preprocessing

PGP-decrypts the payload referenced by an inbound `PipelineEnvelope` when the resolved
config requires it, then forwards the envelope to the next stage. When decryption is not
required the envelope passes through unchanged — one connector covers both shapes, selected
per integration from config.

## Trigger & bindings

- **Trigger**: Service Bus queue (`%Preprocessing:InputQueue%`, connection prefix
  `SERVICE_BUS_NAMESPACE`).
- **In**: `PipelineEnvelope` (v1) — `Source` points at the (possibly encrypted) payload blob.
- **Out**: the envelope with `Output` set to the cleartext location (or unchanged on
  pass-through), sent to `Preprocessing:OutputQueue` with `MessageId = envelope.EventId` for
  native duplicate detection.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Service Bus queue (in) | trigger source | duplicate detection on, 10-min window, `maxDeliveryCount: 5`, DLQ enabled |
| Service Bus queue (out) | forwarding target | duplicate detection on |
| Blob containers (in/out) | ciphertext in, cleartext out | private, no public access |
| Key Vault | PGP private key + optional passphrase | referenced from app settings, never stored inline |
| Managed identity RBAC | least privilege | SB Data Receiver/Sender on the named queues, Storage Blob Data Contributor on both containers, Key Vault Secrets User |

## Configuration

App settings under the `Preprocessing` section; a connector-instance config blob referenced
by `PipelineEnvelope.ConfigBlobUri` can override everything except `InputQueue` (the trigger
binding is fixed at bind time). Resolutions are cached by blob URI + ETag.

| Name | Type | Required | Default | Description |
|---|---|---|---|---|
| `InputQueue` | string | yes | — | Trigger queue |
| `OutputQueue` | string | yes | — | Forwarding target |
| `InputContainer` | string | yes | — | Expected source container; mismatch is dead-lettered |
| `OutputContainer` | string | yes | — | Cleartext destination (same account, same path) |
| `DecryptionRequired` | bool | no | `false` | When false, pass through untouched |
| `PrivateKeySettingName` | string | when decrypting | — | App setting holding the armored private key |
| `PassphraseSettingName` | string | no | — | App setting holding the key passphrase |

See `config/preprocessing.sample.yaml`.

## Behaviour

- **Happy path**: resolve effective config → if `DecryptionRequired`, stream-decrypt the
  source blob into the output container (cleartext never buffered in memory) → forward.
- **Poison** (dead-lettered): malformed envelope (`InvalidEnvelope`), source in an unexpected
  container (`UnexpectedSourceContainer` — the message landed on the wrong instance's queue),
  decryption required but key missing (`MissingDecryptionKey`), invalid or unreachable
  per-instance config (`InvalidConfig`).
- **Transient** (throttling, network, transient Service Bus faults): the message is abandoned
  and the host redelivers up to `maxDeliveryCount`, then the broker dead-letters.

## Observability

- Span `preprocessing.process` per message, tagged with publisher/interface/file.
- Metrics: `messages.processed`, `messages.dead_lettered`, `messages.requeued`,
  `messages.processing_duration_ms`.

## Local development

Run against the Service Bus emulator and Azurite (see `tests/Integration.E2E.Tests`), set
`SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`, `PAYLOAD_STORAGE_ACCOUNT_ENDPOINT` and the
`Preprocessing__*` settings in `local.settings.json`, then `func start`. For decrypt runs,
point `PGP_PRIVATE_KEY` at a test key (generate one with `gpg --export-secret-keys --armor`).

## Deploying

```hcl
module "preprocessing" {
  source                               = "../../functions/preprocessing/infra"
  resource_group_name                  = azurerm_resource_group.integration.name
  location                             = azurerm_resource_group.integration.location
  function_app_plan_id                 = module.platform.function_app_plan_id
  storage_account_name                 = module.platform.storage_account_name
  storage_account_id                   = module.platform.storage_account_id
  artifact_url                         = var.connector_artifacts["preprocessing"]
  servicebus_namespace_id              = module.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = module.platform.servicebus_fully_qualified_namespace
  key_vault_id                         = module.platform.key_vault_id
  app_insights_connection_string       = module.platform.app_insights_connection_string
}
```
