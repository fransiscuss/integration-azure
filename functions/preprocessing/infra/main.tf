# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the preprocessing-specific resources below (queues, containers, scoped RBAC).
# See docs/ARCHITECTURE.md.

resource "azurerm_servicebus_queue" "input" {
  name                                    = var.input_queue_name
  namespace_id                            = var.servicebus_namespace_id
  requires_duplicate_detection            = true
  duplicate_detection_history_time_window = "PT10M"
  max_delivery_count                      = 5
  dead_lettering_on_message_expiration    = true
}

resource "azurerm_servicebus_queue" "output" {
  name                                    = var.output_queue_name
  namespace_id                            = var.servicebus_namespace_id
  requires_duplicate_detection            = true
  duplicate_detection_history_time_window = "PT10M"
  max_delivery_count                      = 5
  dead_lettering_on_message_expiration    = true
}

resource "azurerm_storage_container" "input" {
  name                  = var.input_container_name
  storage_account_id    = var.storage_account_id
  container_access_type = "private"
}

resource "azurerm_storage_container" "output" {
  name                  = var.output_container_name
  storage_account_id    = var.storage_account_id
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
    FUNCTIONS_WORKER_RUNTIME                       = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE                       = var.artifact_url
    SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace = var.servicebus_fully_qualified_namespace
    PAYLOAD_STORAGE_ACCOUNT_ENDPOINT               = "https://${var.storage_account_name}.blob.core.windows.net"
    Preprocessing__InputQueue                      = azurerm_servicebus_queue.input.name
    Preprocessing__OutputQueue                     = azurerm_servicebus_queue.output.name
    Preprocessing__InputContainer                  = azurerm_storage_container.input.name
    Preprocessing__OutputContainer                 = azurerm_storage_container.output.name
    # PGP_PRIVATE_KEY / PGP_KEY_PASSPHRASE hold Key Vault references and are supplied per
    # integration via var.app_settings from the composition layer.
  }, var.app_settings)
  tags = var.tags
}

resource "azurerm_role_assignment" "queue_receiver" {
  scope                = azurerm_servicebus_queue.input.id
  role_definition_name = "Azure Service Bus Data Receiver"
  principal_id         = module.connector_app.principal_id
}

resource "azurerm_role_assignment" "queue_sender" {
  scope                = azurerm_servicebus_queue.output.id
  role_definition_name = "Azure Service Bus Data Sender"
  principal_id         = module.connector_app.principal_id
}

resource "azurerm_role_assignment" "blob_contributor_input" {
  scope                = azurerm_storage_container.input.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = module.connector_app.principal_id
}

resource "azurerm_role_assignment" "blob_contributor_output" {
  scope                = azurerm_storage_container.output.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = module.connector_app.principal_id
}

resource "azurerm_role_assignment" "keyvault_secrets_user" {
  scope                = var.key_vault_id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = module.connector_app.principal_id
}
