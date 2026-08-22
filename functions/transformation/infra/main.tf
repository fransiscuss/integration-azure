resource "azurerm_servicebus_queue" "input" {
  name         = var.input_queue_name
  namespace_id = var.servicebus_namespace_id

  # Poison messages land on the broker's dead-letter sub-queue either explicitly
  # (unprocessable) or after max_delivery_count redeliveries (persistent transient failure).
  max_delivery_count = 5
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
    FUNCTIONS_WORKER_RUNTIME   = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE   = var.artifact_url
    Transformation__InputQueue = azurerm_servicebus_queue.input.name
  }, var.app_settings)
  tags = var.tags
}

# Scoped RBAC — Service Bus Data Receiver on the input queue only. Data Sender on output
# queues and blob data roles on input/output/config containers belong to the composition
# layer (infra/terraform/modules/integration), since those names come from each
# connector-instance config, not from this module.

resource "azurerm_role_assignment" "input_receiver" {
  scope                = azurerm_servicebus_queue.input.id
  role_definition_name = "Azure Service Bus Data Receiver"
  principal_id         = module.connector_app.principal_id
}
