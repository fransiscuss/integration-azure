# This module now uses the generic connector-app module for the Function App.
# This connector owns no data resources: the queues, the output container and
# the Cosmos ledger container are pipeline-level and belong to the platform /
# integration composition layer.

variable "name" {
  type        = string
  description = "Globally unique Function App name"
  default     = "func-postprocessing"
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
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the postprocessing connector's build artifact"
}

variable "cosmos_database_name" {
  type    = string
  default = "integration"
}

variable "ledger_container_name" {
  type    = string
  default = "ledger"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "app_settings" {
  type        = map(string)
  default     = {}
  description = "Per-integration settings: Postprocessing__InputQueue/OutputQueue/OutputAccountEndpoint/OutputContainer/RecipientPublicKey"
}
