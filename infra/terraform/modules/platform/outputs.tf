output "resource_group_name" {
  value = azurerm_resource_group.this.name
}

output "location" {
  value = azurerm_resource_group.this.location
}

output "function_app_plan_id" {
  value = azurerm_service_plan.this.id
}

output "storage_account_name" {
  value = azurerm_storage_account.this.name
}

output "storage_account_id" {
  value = azurerm_storage_account.this.id
}

output "storage_primary_blob_endpoint" {
  value = azurerm_storage_account.this.primary_blob_endpoint
}

output "config_container_name" {
  value = azurerm_storage_container.config.name
}

output "servicebus_namespace_id" {
  value = azurerm_servicebus_namespace.this.id
}

output "servicebus_endpoint" {
  value = azurerm_servicebus_namespace.this.endpoint
}

output "servicebus_fully_qualified_namespace" {
  value = regex("^(?:https?|sb)://([^/:]+)", azurerm_servicebus_namespace.this.endpoint)[0]
}

output "cosmos_account_name" {
  value = azurerm_cosmosdb_account.this.name
}

output "cosmos_endpoint" {
  value = azurerm_cosmosdb_account.this.endpoint
}

output "cosmos_database_name" {
  value = azurerm_cosmosdb_sql_database.this.name
}

output "key_vault_id" {
  value = azurerm_key_vault.this.id
}

output "app_insights_connection_string" {
  value     = azurerm_application_insights.this.connection_string
  sensitive = true
}
