# This module now uses the generic connector-app module for the Function App and keeps
# only facade-specific resources: the idempotency Cosmos container and config-container RBAC.

variable "name" {
  type        = string
  description = "Globally unique Function App name"
  default     = "func-facade"
}

variable "resource_group_name" {
  type = string
}

variable "location" {
  type = string
}

variable "function_app_plan_id" {
  type        = string
  description = "Flex Consumption plan id from the platform module"
}

variable "storage_account_name" {
  type = string
}

variable "storage_account_id" {
  type        = string
  description = "Used as the scope for the Function App's storage RBAC assignments"
}

variable "config_container_name" {
  type    = string
  default = "config"
}

variable "artifact_url" {
  type        = string
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the facade connector's build artifact"
}

variable "cosmos_account_name" {
  type = string
}

variable "cosmos_database_name" {
  type    = string
  default = "integration"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "app_settings" {
  type    = map(string)
  default = {}
}

variable "tags" {
  type        = map(string)
  default     = {}
  description = "Extra tags applied to the Function App"
}
