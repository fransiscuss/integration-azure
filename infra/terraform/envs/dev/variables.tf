variable "environment" {
  type        = string
  default     = "dev"
  description = "Environment name"
}

variable "location" {
  type        = string
  default     = "southeastasia"
  description = "Azure region"
}

variable "name_prefix" {
  type        = string
  default     = "integration"
  description = "Prefix used in resource names"
}

variable "deployer_object_id" {
  type        = string
  default     = null
  description = "Azure AD object id to grant Key Vault Secrets Officer"
}

variable "facade_artifact_url" {
  type        = string
  description = "WEBSITE_RUN_FROM_PACKAGE URL for the facade connector artifact"
}
