variable "environment" {
  type        = string
  description = "Environment name, e.g. dev, tst, prd"
}

variable "location" {
  type        = string
  description = "Azure region for all resources"
}

variable "name_prefix" {
  type        = string
  default     = "integration"
  description = "Prefix used in resource names"
}

variable "storage_replication" {
  type        = string
  default     = "LRS"
  description = "Storage account replication type"
}

variable "config_container_name" {
  type        = string
  default     = "config"
  description = "Name of the blob container used for connector and integration configs"
}

variable "cosmos_database_name" {
  type        = string
  default     = "integration"
  description = "Name of the Cosmos SQL database"
}

variable "deployer_object_id" {
  type        = string
  default     = null
  description = "Azure AD object id to grant Key Vault Secrets Officer"
}

variable "tags" {
  type        = map(string)
  default     = {}
  description = "Additional tags applied to all resources"
}
