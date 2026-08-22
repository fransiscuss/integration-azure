terraform {
  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.0"
    }
  }
}

provider "azurerm" {
  features {}
}

locals {
  spec = yamldecode(file("${path.module}/../../../../integrations/sample-facade.yaml"))
}

module "platform" {
  source             = "../../modules/platform"
  environment        = var.environment
  location           = var.location
  name_prefix        = var.name_prefix
  deployer_object_id = var.deployer_object_id
}

module "facade" {
  source = "../../../../functions/facade/infra"

  name                           = "func-${local.spec.name}-facade-${var.environment}"
  resource_group_name            = module.platform.resource_group_name
  location                       = module.platform.location
  function_app_plan_id           = module.platform.function_app_plan_id
  storage_account_name           = module.platform.storage_account_name
  storage_account_id             = module.platform.storage_account_id
  config_container_name          = module.platform.config_container_name
  app_insights_connection_string = module.platform.app_insights_connection_string
  artifact_url                   = var.facade_artifact_url
  cosmos_account_name            = module.platform.cosmos_account_name
  cosmos_database_name           = module.platform.cosmos_database_name
}
