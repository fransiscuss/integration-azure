# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the decompress-specific resources below (queues, temp container, scoped RBAC).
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

resource "azurerm_storage_container" "temp" {
  name                  = var.temp_container_name
  storage_account_id    = var.storage_account_id
  container_access_type = "private"
}

resource "azurerm_linux_function_app" "decompress" {
  name                = "func-decompress"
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
    FUNCTIONS_WORKER_RUNTIME                = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE                = var.artifact_url
    SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace = var.servicebus_fully_qualified_namespace
    INPUT_QUEUE                             = azurerm_servicebus_queue.input.name
    Decompress__Output__Container           = azurerm_storage_container.temp.name
    Decompress__Output__Queue               = azurerm_servicebus_queue.output.name
  }, var.app_settings)
}

# Scoped RBAC — receiver on the input queue, sender on the output queue, blob contributor on
# the temp container. Source-archive read access spans the accounts the composition layer
# wires in, so it is granted there, not here.

resource "azurerm_role_assignment" "queue_receiver" {
  scope                = azurerm_servicebus_queue.input.id
  role_definition_name = "Azure Service Bus Data Receiver"
  principal_id         = azurerm_linux_function_app.decompress.identity[0].principal_id
}

resource "azurerm_role_assignment" "queue_sender" {
  scope                = azurerm_servicebus_queue.output.id
  role_definition_name = "Azure Service Bus Data Sender"
  principal_id         = azurerm_linux_function_app.decompress.identity[0].principal_id
}

resource "azurerm_role_assignment" "blob_contributor" {
  scope                = azurerm_storage_container.temp.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_linux_function_app.decompress.identity[0].principal_id
}
