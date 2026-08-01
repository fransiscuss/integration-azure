output "function_app_id" {
  value = azurerm_linux_function_app.publish.id
}

output "principal_id" {
  value = azurerm_linux_function_app.publish.identity[0].principal_id
}

output "lock_container_name" {
  value = azurerm_storage_container.poll_lock.name
}
