# Design — Phase 5 chunk 1: shared Terraform modules

## Context

The `integration-azure` repo has all 13 connectors implemented in `functions/` and shared libraries in `shared/`.
Phase 5 of the approved plan adds the Infrastructure-as-Code layer. This design covers the first chunk:
foundational Terraform modules that later pieces (integration composition, CI/CD workflows, environment
compositions) depend on.

The full plan lives at `/home/frans/.claude/plans/fizzy-questing-pillow.md`. This document is scoped to the first
Phase 5 slice only.

## Scope

Create two modules under `infra/terraform/modules/`:

1. **`platform/`** — shared Azure estate used by every connector instance.
2. **`connector-app/`** — generic module that creates one Function App from one connector artifact.

Out of scope for this chunk:

- `infra/terraform/modules/integration/` (composition layer)
- `infra/terraform/envs/{dev,tst,prd}/`
- `infra/bicep/`
- `.github/workflows/`
- Refactoring the existing per-connector `functions/*/infra/*.tf` files to call `connector-app`

Those follow once the modules below are in place.

## Decision: minimal viable baseline

- No VNet, private endpoints, or private DNS zones in this chunk. They add subscription/network-specific
  configuration that is hard to validate generically and can be added later without changing module interfaces.
- Provider pinned to `hashicorp/azurerm ~> 4.0`.
- Storage replication defaults to `LRS` to keep dev cost low; overridable via variable.
- Key Vault starts empty; secrets are populated by the composition layer or out-of-band.

## Module 1: `infra/terraform/modules/platform/`

### Resources

| Resource | Purpose |
|---|---|
| `azurerm_resource_group` | Shared resource group for the environment |
| `azurerm_service_plan` | Flex Consumption plan: `os_type = "Linux"`, `sku_name = "FC1"` |
| `azurerm_storage_account` | Function app state, payload blobs, config blobs |
| `azurerm_storage_container` | `config` container for integration/connector configs |
| `azurerm_servicebus_namespace` | Service Bus namespace, managed-identity only |
| `azurerm_cosmosdb_account` | Serverless Cosmos DB account for the ledger |
| `azurerm_cosmosdb_sql_database` | Default database `integration` |
| `azurerm_log_analytics_workspace` | Logs for App Insights and Function Apps |
| `azurerm_application_insights` | Workspace-based monitoring |
| `azurerm_key_vault` | Standard SKU, RBAC authorization model |
| `azurerm_role_assignment` | Grants the deployer `Key Vault Secrets Officer` so secrets can be seeded |

### Variables

| Name | Type | Default | Description |
|---|---|---|---|
| `environment` | string | — | dev / tst / prd, used in naming and tags |
| `location` | string | — | Azure region |
| `name_prefix` | string | `"integration"` | Prefix for resource names |
| `storage_replication` | string | `"LRS"` | Storage account replication type |
| `deployer_object_id` | string | `null` | Azure AD object id to grant Key Vault Secrets Officer |
| `tags` | map(string) | `{}` | Extra tags merged into all resources |

### Outputs

All values needed by `connector-app` and by the future integration module:

- `resource_group_name`
- `location`
- `function_app_plan_id`
- `storage_account_name`
- `storage_account_id`
- `storage_primary_blob_endpoint`
- `config_container_name`
- `servicebus_namespace_id`
- `servicebus_fully_qualified_namespace`
- `cosmos_account_name`
- `cosmos_endpoint`
- `cosmos_database_name`
- `key_vault_id`
- `app_insights_connection_string` (sensitive)

## Module 2: `infra/terraform/modules/connector-app/`

### Purpose

Create one Function App running a single connector artifact. This module replaces the duplicated
`azurerm_linux_function_app` blocks currently inlined in every per-connector module, making the
composition layer small and predictable.

### Resources

| Resource | Purpose |
|---|---|
| `azurerm_linux_function_app` | The Function App: .NET 10 isolated worker on the Flex Consumption plan |
| `azurerm_role_assignment` (×3) | Grant the Function App identity `Storage Blob/Queue/Table Data Contributor` on the shared storage account so the host can boot |

### Variables

| Name | Type | Default | Description |
|---|---|---|---|
| `name` | string | — | Function App name, must be globally unique |
| `resource_group_name` | string | — | From `module.platform` |
| `location` | string | — | From `module.platform` |
| `service_plan_id` | string | — | From `module.platform` |
| `storage_account_name` | string | — | From `module.platform` |
| `storage_account_id` | string | — | From `module.platform`, used for RBAC scope |
| `app_insights_connection_string` | string | — | Sensitive; from `module.platform` |
| `artifact_url` | string | — | `WEBSITE_RUN_FROM_PACKAGE` URL |
| `app_settings` | map(string) | `{}` | Connector-specific settings merged on top of common ones |
| `tags` | map(string) | `{}` | Extra tags |

### Common app settings

Merged before `var.app_settings`:

- `FUNCTIONS_WORKER_RUNTIME = "dotnet-isolated"`
- `WEBSITE_RUN_FROM_PACKAGE = var.artifact_url`
- `APPLICATIONINSIGHTS_CONNECTION_STRING = var.app_insights_connection_string`

### Outputs

- `function_app_id`
- `principal_id` — system-assigned managed identity object id
- `default_hostname`
- `name`

## Wiring with the rest of the repo

- The future `infra/terraform/modules/integration/` module will call both `platform` and `connector-app`,
  once per connector instance in an integration YAML.
- The existing `functions/*/infra/*.tf` files remain untouched in this chunk. They will be refactored after
  `connector-app` proves itself through the integration module.
- Per-connector RBAC (Service Bus receiver/sender, Cosmos container scoped roles, etc.) stays in the
  per-connector modules or in the integration module, not in `connector-app`.

## Validation

- `terraform fmt -check`
- `terraform validate` inside `infra/terraform/modules/platform/` and `infra/terraform/modules/connector-app/`
- `terraform plan` is intentionally deferred until the environment composition layer is written, because the
  modules require no Azure credentials for `validate` but do need them for `plan`.

## Files to create

```
infra/terraform/modules/platform/
├─ main.tf
├─ variables.tf
├─ outputs.tf
└─ README.md

infra/terraform/modules/connector-app/
├─ main.tf
├─ variables.tf
├─ outputs.tf
└─ README.md
```

## Open items for later chunks

- Remote Terraform backend configuration (`backend.tf` per environment).
- VNet integration and private endpoints.
- Diagnostic settings, alerts, and workbook.
- CI workflows to run `terraform fmt/validate/plan`.
