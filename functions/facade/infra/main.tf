resource "azurerm_cosmosdb_sql_container" "idempotency" {
  name                = "idempotency"
  resource_group_name = var.resource_group_name
  account_name        = var.cosmos_account_name
  database_name       = var.cosmos_database_name
  partition_key_paths = ["/id"]

  default_ttl = -1 # per-item ttl, set by IdempotencyStore at write time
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
    CONFIG_CONTAINER               = var.config_container_name
    COSMOSDB_DATABASE              = var.cosmos_database_name
    COSMOSDB_IDEMPOTENCY_CONTAINER = azurerm_cosmosdb_sql_container.idempotency.name
  }, var.app_settings)
  tags = var.tags
}

# Scoped RBAC — Storage Blob Data Reader on the config container, Cosmos data role on the
# idempotency container. Event Grid / Service Bus Data Sender grants belong to the
# composition layer (infra/terraform/modules/integration), since sink endpoints are defined
# per-route in routes.yaml, not known to this module.

resource "azurerm_role_assignment" "config_reader" {
  scope                = var.storage_account_id
  role_definition_name = "Storage Blob Data Reader"
  principal_id         = module.connector_app.principal_id
}

resource "azurerm_role_assignment" "idempotency_contributor" {
  scope                = azurerm_cosmosdb_sql_container.idempotency.id
  role_definition_name = "Cosmos DB Built-in Data Contributor"
  principal_id         = module.connector_app.principal_id
}
