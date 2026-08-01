output "function_app_id" {
  value = azurerm_linux_function_app.postprocessing.id
}

output "principal_id" {
  value = azurerm_linux_function_app.postprocessing.identity[0].principal_id
}
