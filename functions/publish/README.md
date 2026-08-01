# publish

Scheduled SFTP pickup. On a cron timer the connector lists a remote in-directory, keeps the
files whose names match a configured regex and whose last-write time is at least `minAge`
old (the guard against downloading a file mid-write), streams each one to every configured
blob destination, then archives or deletes the remote file according to `onSuccess`. Named
regex groups captured from the file name become tokens available to destination filename
templates. Everything — server, credentials, pattern, destinations, post-success action —
comes from config; there is no integration-specific code.

## Trigger & bindings

- **Trigger**: timer, schedule from the `SCHEDULE` app setting (cron expression, e.g.
  `0 */5 * * * *` for every five minutes).
- **In**: files listed from `sftp.inDirectory` on the configured SFTP server, filtered by
  `filePattern` and `minAge`.
- **Out**: one blob per entry in `destinations[]` (container + path prefix + filename
  template), uploaded with `overwrite: true` so a retried poll is idempotent. Downstream
  connectors react to the blob-created events; this connector does not send messages.

## Infrastructure required

| Resource | Purpose | Required settings |
|---|---|---|
| Blob container | lease-lock marker | private, no public access; holds the single marker blob leased by `BlobLeaseLock` to keep the poll singleton |
| Blob container(s) | file destinations | one per distinct `destinations[].container` across all instances of this connector; container and path prefix are config, not infra-fixed |
| Managed identity RBAC | least privilege | Storage Blob Data Contributor on the storage account holding the lock and destination containers; Key Vault Secrets User on the vault when SFTP credentials are Key Vault references |
| SFTP server | file source | reachable from the Function App (VNet integration or public endpoint); host key/credentials managed outside this module |
| App Insights / Log Analytics | telemetry | connection string via app setting |

## Configuration

### App settings

| Setting | Required | Description |
|---|---|---|
| `SCHEDULE` | yes | Cron expression for the poll timer |
| `STORAGE_ACCOUNT_ENDPOINT` | yes | Blob endpoint of the account holding the lock and destination containers |
| `LOCK_CONTAINER` | no (default `publish-locks`) | Container holding the lease marker blob |
| `Publish__Sftp__Host` | yes | SFTP host |
| `Publish__Sftp__Port` | no (default `22`) | SFTP port |
| `Publish__Sftp__Username` | yes | SFTP username |
| `Publish__Sftp__Password` | one of the two | Password auth. May be a Key Vault reference — the value is already resolved by the time the connector reads it |
| `Publish__Sftp__PrivateKey` | one of the two | PEM private key auth. May be a Key Vault reference |
| `Publish__Sftp__Passphrase` | no | Only valid together with `Publish__Sftp__PrivateKey` |
| `Publish__InDirectory` | yes | Remote directory to poll |
| `Publish__FilePattern` | yes | Regex a file name must match; named groups (e.g. `(?<ts>…)`) become template tokens |
| `Publish__MinAge` | no (default `00:05:00`) | Files younger than this are skipped, so a file is never downloaded mid-write |
| `Publish__OnSuccess` | no (default `archive`) | `archive` moves the remote file to `ArchiveDirectory`; `delete` removes it |
| `Publish__ArchiveDirectory` | when `archive` | Remote directory archived files are moved into |
| `Publish__Destinations__0__Container`, `…__PathPrefix`, `…__FileNameTemplate` | at least one destination | Blob destination. The template is an expression template (e.g. `INV_${$route['ts']}.zip`) fed by the regex tokens |
| `Publish__Publisher`, `Publish__InterfaceName` | no (defaults `publish` / `sftp-poll`) | Business keys stamped onto telemetry spans |

### Config document

Full field reference: `config/publish.schema.json`. Worked example: `config/publish.sample.yaml`.
The YAML form is the connector's config contract; deployment maps it onto the `Publish__*`
app settings above (secrets as Key Vault references).

## Behaviour

- **Happy path**: acquire the poll lease → list `inDirectory` (regex + `minAge` applied
  inside `ISftpClient.ListAsync`) → for each file, extract named-group tokens → for each
  destination, render the filename template and stream the remote file to the blob → move
  the remote file to `archiveDirectory` (`onSuccess: archive`) or delete it (`delete`).
- **Lease not acquired**: another instance holds the lock — the run logs and exits
  immediately. There is no in-process retry; the other instance is doing the work.
- **Whole-poll failure** (SFTP unreachable, listing throws): logged, run ends. Nothing is
  downloaded or archived; the next timer tick retries.
- **Per-file failure** (unreadable file, blob upload throttled): logged with the file name,
  the remote file is left in place, and the poll continues with the remaining files. The
  file is picked up again on a later poll — because uploads are `overwrite: true`, a retry
  after a partial fan-out does not corrupt already-uploaded destinations.
- **Nothing dead-letters**: a timer has no input message. There is also no poison-file
  quarantine — an unreadable file is logged and skipped each poll rather than retried
  in-process, so it surfaces in logs/alerts without blocking the batch.
- **Scale-out**: the `BlobLeaseLock` already guarantees only one instance polls per tick.
  Even so, deploy with `WEBSITE_MAX_DYNAMIC_SCALE_OUT_SIZE = 1` — extra instances can never
  do useful work here.

## Observability

- Span `publish.file` per remote file, tagged `integration.publisher`,
  `integration.interface`, `integration.file_name`, plus `publish.outcome`
  (`published` / `failed`).
- Counter `messages.processed` (files published per run) under the `IntegrationAzure.publish`
  meter.
- Poll-level failures and per-file failures are logged as errors with the directory / file
  path in the message.

## Local development

```bash
cd functions/publish
func start
```

Requires `local.settings.json` (not committed) with the app settings above. Point
`STORAGE_ACCOUNT_ENDPOINT` at Azurite, create the lock and destination containers there,
and run an SFTP server locally (e.g. `atmoz/sftp`) with a few files in the in-directory.

## Deploying

```hcl
module "publish" {
  source     = "../../infra/terraform/modules/connector-app"
  name       = "publish"
  role       = "publish"
  artifact   = var.connector_artifacts["publish"]
  platform   = module.platform
  app_settings = {
    STORAGE_ACCOUNT_ENDPOINT = module.platform.storage_blob_endpoint
    SCHEDULE                 = "0 */5 * * * *"
    Publish__Sftp__Host      = var.sftp_host
    Publish__Sftp__PrivateKey = "@Microsoft.KeyVault(SecretUri=${module.platform.keyvault_uri}secrets/sftp-private-key)"
    # ... remaining Publish__* settings per config/publish.schema.json
  }
}
```

See `functions/publish/infra/` for the connector's own resource declarations (lock
container, Function App, storage RBAC). Destination containers are provisioned per
integration, not by this module, since they depend on the configured `destinations[]`.
