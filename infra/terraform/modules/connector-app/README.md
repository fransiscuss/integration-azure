# Connector-app module

Generic module that creates one Azure Function App running a single .NET 10 isolated worker
connector artifact on a Flex Consumption plan.

## Usage

```hcl
module "connector" {
  source                         = "../../modules/connector-app"
  name                           = "func-partner-a-publish-dev"
  resource_group_name            = module.platform.resource_group_name
  location                       = module.platform.location
  service_plan_id                = module.platform.function_app_plan_id
  storage_account_name           = module.platform.storage_account_name
  storage_account_id             = module.platform.storage_account_id
  app_insights_connection_string = module.platform.app_insights_connection_string
  artifact_url                   = "https://.../publish.zip"
}
```

## Notes

- The Function App uses a system-assigned managed identity and managed-identity access to the shared storage account.
- The module grants the identity `Storage Blob/Queue/Table Data Contributor` on the supplied storage account so the Functions host can boot.
- Connector-specific RBAC (Service Bus, Cosmos, Event Grid, Key Vault) must be granted by the caller or composition layer.
