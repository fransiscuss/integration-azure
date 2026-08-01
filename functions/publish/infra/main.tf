resource "azurerm_storage_container" "poll_lock" {
  name                  = var.lock_container_name
  storage_account_name  = var.storage_account_name
  container_access_type = "private"
}

resource "azurerm_linux_function_app" "publish" {
  name                = "func-publish"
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
    FUNCTIONS_WORKER_RUNTIME         = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE         = var.artifact_url
    WEBSITE_MAX_DYNAMIC_SCALE_OUT_SIZE = "1" # the lease makes scale-out safe but never useful
    LOCK_CONTAINER                   = azurerm_storage_container.poll_lock.name
  }, var.app_settings)
}

# Contributor at account scope — destination containers are named per instance in config
# (destinations[]), not known to this module; the same grant covers the lease marker blob
# in the lock container. Key Vault Secrets User belongs to the composition layer, which
# knows whether credentials are deployed as Key Vault references.
resource "azurerm_role_assignment" "blob_contributor" {
  scope                = "${azurerm_linux_function_app.publish.id}/../../providers/Microsoft.Storage/storageAccounts/${var.storage_account_name}"
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_linux_function_app.publish.identity[0].principal_id
}
