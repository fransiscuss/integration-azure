# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the facade-specific resources below (RBAC scoped to sinks, idempotency
# container). See docs/ARCHITECTURE.md.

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

variable "config_container_name" {
  type    = string
  default = "facade-config"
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
