output "function_app_id" {
  value = azurerm_linux_function_app.apidelivery.id
}

output "principal_id" {
  value = azurerm_linux_function_app.apidelivery.identity[0].principal_id
}
