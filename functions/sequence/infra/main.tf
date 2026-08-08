# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the sequence-specific resources below (queues, scoped RBAC).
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

resource "azurerm_linux_function_app" "sequence" {
  name                = "func-sequence"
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
    FUNCTIONS_WORKER_RUNTIME                       = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE                       = var.artifact_url
    SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace = var.servicebus_fully_qualified_namespace
    INPUT_QUEUE                                    = azurerm_servicebus_queue.input.name
    Sequence__OutputQueue                          = azurerm_servicebus_queue.output.name
    COSMOSDB_ENDPOINT                              = var.cosmos_endpoint
    COSMOSDB_DATABASE                              = var.cosmos_database_name
    COSMOSDB_LEDGER_CONTAINER                      = var.ledger_container_name
  }, var.app_settings)
}

# The input queue doubles as the scheduled-requeue target, so the app needs both receiver
# and sender rights on it.
resource "azurerm_role_assignment" "queue_receiver" {
  scope                = azurerm_servicebus_queue.input.id
  role_definition_name = "Azure Service Bus Data Receiver"
  principal_id         = azurerm_linux_function_app.sequence.identity[0].principal_id
}

resource "azurerm_role_assignment" "queue_sender_input" {
  scope                = azurerm_servicebus_queue.input.id
  role_definition_name = "Azure Service Bus Data Sender"
  principal_id         = azurerm_linux_function_app.sequence.identity[0].principal_id
}

resource "azurerm_role_assignment" "queue_sender_output" {
  scope                = azurerm_servicebus_queue.output.id
  role_definition_name = "Azure Service Bus Data Sender"
  principal_id         = azurerm_linux_function_app.sequence.identity[0].principal_id
}
