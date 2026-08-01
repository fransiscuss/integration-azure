# postprocessing

PGP-encrypts a file on its way out of the pipeline. A Service Bus message carrying a
`PipelineEnvelope` arrives; the connector streams the source blob through
`Integration.Connectors.Crypto.IPgpService` using the recipient's public key (an app setting
deployed as a Key Vault reference), uploads the ciphertext to the configured output
container, transitions the pipeline ledger record to `Ready` — the state `delivery` and
`sender` wait for — and forwards the updated envelope to the output queue. One deployed
instance serves one recipient/key/output combination; adding another is config, not code.

## Trigger & bindings

- **Trigger**: Service Bus queue, name from the `Postprocessing:InputQueue` app setting,
  managed-identity connection (`SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace`). Settlement
  is explicit (`AutoCompleteMessages = false`).
- **In**: `PipelineEnvelope` v1 as a JSON message body. `Source` points at the payload to
  encrypt, on any storage account the pipeline uses.
- **Out**: the same envelope with `Output` set to the encrypted blob, JSON-serialized to the
  `Postprocessing:OutputQueue` queue. `MessageId` is the envelope's `EventId`, so a queue
  with duplicate detection absorbs redelivery-after-send retries.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Blob container (output) | encrypted payloads land here, at `<source path><encryptedFileSuffix>` | private; name from `Postprocessing:OutputContainer`, account from `Postprocessing:OutputAccountEndpoint` |
| Blob container(s) (source) | payloads to encrypt | whichever account/container each envelope's `Source` references; the identity needs read access across pipeline storage accounts |
| Cosmos container | pipeline ledger | partition key `/interface`; name from `COSMOSDB_LEDGER_CONTAINER` (default `ledger`) in database `COSMOSDB_DATABASE` (default `integration`) |
| Service Bus queue (trigger) | input | name from `Postprocessing:InputQueue`; `maxDeliveryCount` is the retry budget for transient failures |
| Service Bus queue (sink) | output | name from `Postprocessing:OutputQueue`; duplicate detection recommended since the connector sets a deterministic `MessageId` |
| Key Vault secret | recipient PGP public key | referenced by `Postprocessing:RecipientPublicKey` via `@Microsoft.KeyVault(...)` |
| Managed identity RBAC | least privilege | Storage Blob Data Reader (source accounts), Storage Blob Data Contributor (output container), Cosmos SQL data role (ledger), Service Bus Data Receiver (trigger), Service Bus Data Sender (sink), Key Vault Secrets User |
| App Insights / Log Analytics | telemetry | connection string via app setting |

## Configuration

### App settings

| Setting | Required | Description |
|---|---|---|
| `SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace` | yes | Managed-identity Service Bus binding (trigger + sender) |
| `COSMOSDB_ENDPOINT` | yes | Cosmos account endpoint holding the ledger |
| `COSMOSDB_DATABASE` | no (default `integration`) | Ledger database |
| `COSMOSDB_LEDGER_CONTAINER` | no (default `ledger`) | Ledger container, partition key `/interface` |
| `Postprocessing__InputQueue` | yes | Trigger queue name |
| `Postprocessing__OutputQueue` | yes | Queue the updated envelope is forwarded to |
| `Postprocessing__OutputAccountEndpoint` | yes | Blob endpoint of the output storage account |
| `Postprocessing__OutputContainer` | yes | Container for encrypted payloads |
| `Postprocessing__RecipientPublicKey` | yes, at runtime | Armored PGP public key; deploy as a Key Vault reference. Not validated at startup — see Behaviour |
| `Postprocessing__EncryptedFileSuffix` | no (default `.pgp`) | Suffix appended to the source blob path to form the output path |

The `Postprocessing__*` shape as a document: `config/postprocessing.schema.json` (field
reference) and `config/postprocessing.sample.yaml` (worked example).

## Behaviour

- **Happy path**: read the ledger record (`{publisher}:{interface}:{fileName}`, partition
  key = interface) → open the source blob → stream-encrypt with the recipient public key →
  upload to `<output container>/<source path><encryptedFileSuffix>` (overwrite — the name is
  deterministic, so redeliveries are idempotent) → `UpdateAsync` the ledger record with
  `Status = Ready` (ETag optimistic concurrency is enforced by the shared Cosmos
  implementation) → send the envelope with `Output` set → complete the message.
- **Transient failure** (blob/Service Bus/Cosmos throttling 429/408/449/5xx, network,
  timeout, `LedgerConcurrencyException`): the message is **abandoned** and the host
  redelivers up to `maxDeliveryCount`. A redelivery re-encrypts and overwrites the same
  output blob and re-marks `Ready`, both no-ops if the first attempt got that far; a send
  that already succeeded is absorbed by duplicate detection on the output queue.
- **Dead-lettered** (never retried by this connector):
  - `InvalidEnvelope` — body is not a deserializable `PipelineEnvelope`.
  - `MissingPublicKey` — `Postprocessing:RecipientPublicKey` is unset or resolved empty.
    Deliberately per message rather than at startup: a late-resolving Key Vault reference or
    a mid-rotation key should surface in the DLQ, not stop the host.
  - `LedgerRecordMissing` — no ledger row for this envelope; ingestion creates the row before
    this queue is reached, so a miss means a hand-built or misrouted message.
  - `SourceReadFailed` — non-transient source read error (e.g. the blob is gone).
  - `EncryptionFailed` — the PGP step threw with this key + payload, most often unusable key
    material. Deterministic, so retried messages would fail identically.
  - `OutputWriteFailed` — non-transient upload error (e.g. RBAC or container misconfigured).
  - `OutputSendFailed` — non-transient send error (e.g. `MessagingEntityNotFound` from a
    wrong `Postprocessing:OutputQueue`).
- **Unexpected exceptions** propagate to the host, which abandons the message; the broker
  dead-letters after `maxDeliveryCount`. Nothing is swallowed silently.

## Observability

- Span `postprocessing.process` per message, tagged `integration.publisher`,
  `integration.interface`, `integration.file_name`.
- Counters `messages.processed`, `messages.dead_lettered`, `messages.requeued` under the
  `IntegrationAzure.postprocessing` meter.
- W3C trace context propagates through the Service Bus SDK send; the envelope's
  `CorrelationId` is carried onto the outgoing message.
- `/health/live` and `/health/ready` (probes: trigger queue exists, ledger container
  readable, output container readable).

## Local development

```bash
cd functions/postprocessing
func start
```

Requires `local.settings.json` (not committed) with the app settings above pointed at the
Service Bus emulator, the Cosmos emulator, and Azurite, plus a throwaway PGP keypair for
`Postprocessing__RecipientPublicKey` (inline is fine locally) and a ledger row matching the
test envelope.

## Deploying

```hcl
module "postprocessing" {
  source    = "../../infra/terraform/modules/connector-app"
  name      = "postprocessing"
  role      = "postprocessing"
  artifact  = var.connector_artifacts["postprocessing"]
  platform  = module.platform
  app_settings = {
    COSMOSDB_ENDPOINT                        = module.platform.cosmos_endpoint
    SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace = module.platform.servicebus_namespace
    Postprocessing__InputQueue               = "compress-output"
    Postprocessing__OutputQueue              = "delivery"
    Postprocessing__OutputAccountEndpoint    = module.platform.output_storage_endpoint
    Postprocessing__OutputContainer          = "encrypted"
    Postprocessing__RecipientPublicKey       = "@Microsoft.KeyVault(SecretUri=${module.platform.keyvault_uri}secrets/recipient-pgp-public-key)"
  }
}
```

See `functions/postprocessing/infra/` for the connector's own resource declarations. The
queues and the ledger container are pipeline-level resources — they belong to the platform /
integration composition layer, not to this module, which is why only the Function App and
its app settings live there.
