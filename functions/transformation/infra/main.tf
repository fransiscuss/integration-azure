resource "azurerm_servicebus_queue" "input" {
  name         = var.input_queue_name
  namespace_id = var.servicebus_namespace_id

  # Poison messages land on the broker's dead-letter sub-queue either explicitly
  # (unprocessable) or after max_delivery_count redeliveries (persistent transient failure).
  max_delivery_count = 5
}

resource "azurerm_linux_function_app" "transformation" {
  name                = "func-transformation"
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
    FUNCTIONS_WORKER_RUNTIME   = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE   = var.artifact_url
    Transformation__InputQueue = azurerm_servicebus_queue.input.name
  }, var.app_settings)
}

# Scoped RBAC — Service Bus Data Receiver on the input queue only. Data Sender on output
# queues and blob data roles on input/output/config containers belong to the composition
# layer (infra/terraform/modules/integration), since those names come from each
# connector-instance config, not from this module.

resource "azurerm_role_assignment" "input_receiver" {
  scope                = azurerm_servicebus_queue.input.id
  role_definition_name = "Azure Service Bus Data Receiver"
  principal_id         = azurerm_linux_function_app.transformation.identity[0].principal_id
}
