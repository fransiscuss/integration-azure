output "function_app_id" {
  value = azurerm_linux_function_app.facade.id
}

output "principal_id" {
  value = azurerm_linux_function_app.facade.identity[0].principal_id
}

output "idempotency_container_name" {
  value = azurerm_cosmosdb_sql_container.idempotency.name
}
