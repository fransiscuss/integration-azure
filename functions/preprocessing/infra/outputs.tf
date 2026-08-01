output "function_app_id" {
  value = azurerm_linux_function_app.preprocessing.id
}

output "principal_id" {
  value = azurerm_linux_function_app.preprocessing.identity[0].principal_id
}

output "input_queue_name" {
  value = azurerm_servicebus_queue.input.name
}

output "output_queue_name" {
  value = azurerm_servicebus_queue.output.name
}
