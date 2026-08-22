# This module now uses the generic connector-app module for the Function App and keeps
# only publish-specific resources: the lock container and storage RBAC.

variable "name" {
  type        = string
  description = "Globally unique Function App name"
  default     = "func-publish"
}

variable "resource_group_name" {
  type = string
}

variable "location" {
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

variable "function_app_plan_id" {
  type        = string
  description = "Flex Consumption plan id from the platform module"
}

variable "storage_account_name" {
  type = string
}

variable "lock_container_name" {
  type    = string
  default = "publish-locks"
}

variable "artifact_url" {
  type        = string
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the publish connector's build artifact"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "app_settings" {
  type    = map(string)
  default = {}
}
