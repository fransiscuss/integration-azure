# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the subscription-specific resources below (input queue, ledger container,
# scoped RBAC). Output queues belong to the downstream connectors' own modules; this module
# only grants sender rights on the names passed in var.route_queues.
# See docs/ARCHITECTURE.md.

resource "azurerm_servicebus_queue" "input" {
  name                                    = var.input_queue_name
  namespace_id                            = var.servicebus_namespace_id
  requires_duplicate_detection            = true
  duplicate_detection_history_time_window = "PT10M"
  max_delivery_count                      = 5
  dead_lettering_on_message_expiration    = true
}

resource "azurerm_cosmosdb_sql_container" "ledger" {
  name                = var.ledger_container_name
  resource_group_name = var.resource_group_name
  account_name        = var.cosmos_account_name
  database_name       = var.cosmos_database_name
  partition_key_paths = ["/interface"]
}

resource "azurerm_linux_function_app" "subscription" {
  name                = "func-subscription"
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
    INPUT_QUEUE_NAME                               = azurerm_servicebus_queue.input.name
    COSMOSDB_ENDPOINT                              = var.cosmos_endpoint
    COSMOSDB_DATABASE                              = var.cosmos_database_name
    LEDGER_CONTAINER                               = azurerm_cosmosdb_sql_container.ledger.name
    # Route target app settings (DECOMPRESS_QUEUE_NAME etc.) are merged in from
    # var.app_settings by the composition layer, which owns the queue topology.
  }, var.app_settings)
}

resource "azurerm_role_assignment" "queue_receiver" {
  scope                = azurerm_servicebus_queue.input.id
  role_definition_name = "Azure Service Bus Data Receiver"
  principal_id         = azurerm_linux_function_app.subscription.identity[0].principal_id
}

# Sender rights on each routing target. The queues themselves live in the downstream
# connectors' modules; their ids arrive via var.route_queue_ids.
resource "azurerm_role_assignment" "route_sender" {
  for_each             = var.route_queue_ids
  scope                = each.value
  role_definition_name = "Azure Service Bus Data Sender"
  principal_id         = azurerm_linux_function_app.subscription.identity[0].principal_id
}
