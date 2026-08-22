variable "spec" {
  type        = any
  description = "Decoded integration YAML"
}

variable "environment" {
  type        = string
  description = "Environment name to deploy this integration into"
}

variable "platform" {
  type = object({
    resource_group_name                  = string
    location                             = string
    function_app_plan_id                 = string
    storage_account_name                 = string
    storage_account_id                   = string
    servicebus_namespace_id              = string
    servicebus_fully_qualified_namespace = string
    cosmos_account_name                  = string
    cosmos_endpoint                      = string
    cosmos_database_name                 = string
    key_vault_id                         = string
    app_insights_connection_string       = string
    config_container_name                = string
  })
}

variable "artifacts" {
  type        = map(string)
  default     = {}
  description = "Map of connector name -> WEBSITE_RUN_FROM_PACKAGE URL"
}

variable "tags" {
  type        = map(string)
  default     = {}
  description = "Extra tags applied to all connector instances"
}
