# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the apidelivery-specific resources below (scoped RBAC). The Function App's own
# storage account doubles as the Durable Task hub, so this connector needs broader storage
# rights than the stateless ones. See docs/ARCHITECTURE.md.

resource "azurerm_linux_function_app" "apidelivery" {
  name                = "func-apidelivery"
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
    FUNCTIONS_WORKER_RUNTIME  = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE  = var.artifact_url
    COSMOSDB_ENDPOINT         = var.cosmos_endpoint
    COSMOSDB_DATABASE         = var.cosmos_database_name
    COSMOSDB_LEDGER_CONTAINER = var.ledger_container_name
    # ApiDelivery__Endpoint and auth secrets come from var.app_settings per integration.
  }, var.app_settings)
}

# Task hub state (queues, tables, blobs) lives in the Function App's own storage account.
resource "azurerm_role_assignment" "taskhub_blobs" {
  scope                = var.storage_account_id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_linux_function_app.apidelivery.identity[0].principal_id
}

resource "azurerm_role_assignment" "taskhub_queues" {
  scope                = var.storage_account_id
  role_definition_name = "Storage Queue Data Contributor"
  principal_id         = azurerm_linux_function_app.apidelivery.identity[0].principal_id
}

resource "azurerm_role_assignment" "taskhub_tables" {
  scope                = var.storage_account_id
  role_definition_name = "Storage Table Data Contributor"
  principal_id         = azurerm_linux_function_app.apidelivery.identity[0].principal_id
}

resource "azurerm_role_assignment" "keyvault_secrets_user" {
  scope                = var.key_vault_id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_linux_function_app.apidelivery.identity[0].principal_id
}
