# This module now uses the generic connector-app module for the Function App and keeps
# only webhookdelivery-specific resources: the input queue and scoped RBAC.

variable "name" {
  type        = string
  description = "Globally unique Function App name"
  default     = "func-webhookdelivery"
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
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the webhookdelivery connector's build artifact"
}

variable "servicebus_namespace_id" {
  type = string
}

variable "servicebus_fully_qualified_namespace" {
  type        = string
  description = "e.g. sb-integration-dev.servicebus.windows.net"
}

variable "cosmos_account_name" {
  type = string
}

variable "cosmos_endpoint" {
  type = string
}

variable "cosmos_database_name" {
  type    = string
  default = "integration"
}

variable "ledger_container_name" {
  type    = string
  default = "pipeline"
}

variable "key_vault_id" {
  type        = string
  description = "Key Vault holding the webhook endpoint and auth secrets"
}

variable "input_queue_name" {
  type    = string
  default = "webhookdelivery-in"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "app_settings" {
  type    = map(string)
  default = {}
}
