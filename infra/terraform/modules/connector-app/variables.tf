variable "name" {
  type        = string
  description = "Globally unique Function App name"
}

variable "resource_group_name" {
  type = string
}

variable "location" {
  type = string
}

variable "service_plan_id" {
  type = string
}

variable "storage_account_name" {
  type = string
}

variable "storage_account_id" {
  type        = string
  description = "Used as the scope for the Function App's storage RBAC assignments"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "artifact_url" {
  type        = string
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the connector build artifact"
}

variable "app_settings" {
  type        = map(string)
  default     = {}
  description = "Connector-specific app settings merged on top of common ones"
}

variable "tags" {
  type    = map(string)
  default = {}
}
