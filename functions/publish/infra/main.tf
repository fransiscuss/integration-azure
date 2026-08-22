resource "azurerm_storage_container" "poll_lock" {
  name                  = var.lock_container_name
  storage_account_name  = var.storage_account_name
  container_access_type = "private"
}

module "connector_app" {
  source = "../../../infra/terraform/modules/connector-app"

  name                           = var.name
  resource_group_name            = var.resource_group_name
  location                       = var.location
  service_plan_id                = var.function_app_plan_id
  storage_account_name           = var.storage_account_name
  storage_account_id             = var.storage_account_id
  app_insights_connection_string = var.app_insights_connection_string
  artifact_url                   = var.artifact_url
  app_settings = merge({
    FUNCTIONS_WORKER_RUNTIME           = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE           = var.artifact_url
    WEBSITE_MAX_DYNAMIC_SCALE_OUT_SIZE = "1" # the lease makes scale-out safe but never useful
    LOCK_CONTAINER                     = azurerm_storage_container.poll_lock.name
  }, var.app_settings)
  tags = var.tags
}

# Contributor at account scope — destination containers are named per instance in config
# (destinations[]), not known to this module; the same grant covers the lease marker blob
# in the lock container. Key Vault Secrets User belongs to the composition layer, which
# knows whether credentials are deployed as Key Vault references.
resource "azurerm_role_assignment" "blob_contributor" {
  scope                = var.storage_account_id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = module.connector_app.principal_id
}
