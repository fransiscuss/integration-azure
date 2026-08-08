# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the apidelivery-specific resources (scoped RBAC). See docs/ARCHITECTURE.md.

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
  description = "Function App storage account — also hosts the Durable Task hub state"
}

variable "artifact_url" {
  type        = string
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the apidelivery connector's build artifact"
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
  description = "Key Vault holding the target API credentials"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "app_settings" {
  type    = map(string)
  default = {}
}
