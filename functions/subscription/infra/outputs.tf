output "function_app_id" {
  value = azurerm_linux_function_app.subscription.id
}

output "principal_id" {
  value = azurerm_linux_function_app.subscription.identity[0].principal_id
}

output "input_queue_name" {
  value = azurerm_servicebus_queue.input.name
}

output "ledger_container_name" {
  value = azurerm_cosmosdb_sql_container.ledger.name
}
