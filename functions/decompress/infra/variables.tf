# Standalone for now — once infra/terraform/modules/connector-app lands (phase 5 of the
# delivery plan), this module's Function App resource should be replaced with a call to it,
# keeping only the decompress-specific resources (queues, temp container, scoped RBAC). See
# docs/ARCHITECTURE.md.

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
  type = string
}

variable "artifact_url" {
  type        = string
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the decompress connector's build artifact"
}

variable "servicebus_namespace_id" {
  type = string
}

variable "servicebus_fully_qualified_namespace" {
  type        = string
  description = "e.g. sb-integration-dev.servicebus.windows.net"
}

variable "input_queue_name" {
  type    = string
  default = "decompress-in"
}

variable "output_queue_name" {
  type    = string
  default = "decompress-out"
}

variable "temp_container_name" {
  type    = string
  default = "decompressed-temp"
}

variable "app_insights_connection_string" {
  type      = string
  sensitive = true
}

variable "app_settings" {
  type    = map(string)
  default = {}
}
