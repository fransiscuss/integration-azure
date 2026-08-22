# This module now uses the generic connector-app module for the Function App and keeps
# only transformation-specific resources: the input queue and scoped RBAC.

variable "name" {
  type        = string
  description = "Globally unique Function App name"
  default     = "func-transformation"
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

variable "tags" {
  type        = map(string)
  default     = {}
  description = "Extra tags applied to the Function App"
}

variable "artifact_url" {
  type        = string
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the transformation connector's build artifact"
}

variable "servicebus_namespace_id" {
  type        = string
  description = "Resource id of the Service Bus namespace the input queue lives in"
}

variable "input_queue_name" {
  type    = string
  default = "transformation-in"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "app_settings" {
  type    = map(string)
  default = {}
}
