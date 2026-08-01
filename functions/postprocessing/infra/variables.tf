# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it.
# Unlike facade, this connector owns no data resources: the queues, the output container and
# the Cosmos ledger container are pipeline-level and belong to the platform / integration
# composition layer. See docs/ARCHITECTURE.md.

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
