resource "azurerm_cosmosdb_sql_container" "idempotency" {
  name                = "idempotency"
  resource_group_name = var.resource_group_name
  account_name        = var.cosmos_account_name
  database_name       = var.cosmos_database_name
  partition_key_paths = ["/id"]

  default_ttl = -1 # per-item ttl, set by IdempotencyStore at write time
}

resource "azurerm_linux_function_app" "facade" {
  name                = "func-facade"
  resource_group_name = var.resource_group_name
  location            = var.location
  service_plan_id     = var.function_app_plan_id

  storage_account_name = var.storage_account_name

  identity {
    type = "SystemAssigned"
  }

  site_config {
    application_stack {
      dotnet_version              = "10.0"
      use_dotnet_isolated_runtime = true
    }
    application_insights_connection_string = var.app_insights_connection_string
  }

  app_settings = merge({
    FUNCTIONS_WORKER_RUNTIME        = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE        = var.artifact_url
    CONFIG_CONTAINER                = var.config_container_name
    COSMOSDB_DATABASE               = var.cosmos_database_name
    COSMOSDB_IDEMPOTENCY_CONTAINER  = azurerm_cosmosdb_sql_container.idempotency.name
  }, var.app_settings)
}

# Scoped RBAC — Storage Blob Data Reader on the config container, Cosmos data role on the
# idempotency container. Event Grid / Service Bus Data Sender grants belong to the
# composition layer (infra/terraform/modules/integration), since sink endpoints are defined
# per-route in routes.yaml, not known to this module.

resource "azurerm_role_assignment" "config_reader" {
  scope                = "${azurerm_linux_function_app.facade.id}/../../providers/Microsoft.Storage/storageAccounts/${var.storage_account_name}/blobServices/default/containers/${var.config_container_name}"
  role_definition_name = "Storage Blob Data Reader"
  principal_id         = azurerm_linux_function_app.facade.identity[0].principal_id
}
