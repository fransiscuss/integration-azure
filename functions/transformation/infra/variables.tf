# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the transformation-specific resources below (input queue, scoped RBAC).
# See docs/ARCHITECTURE.md.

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
