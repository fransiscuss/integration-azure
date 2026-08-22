output "function_app_id" {
  value = module.connector_app.function_app_id
}

output "principal_id" {
  value = module.connector_app.principal_id
}

output "default_hostname" {
  value = module.connector_app.default_hostname
}

output "lock_container_name" {
  value = azurerm_storage_container.poll_lock.name
}
