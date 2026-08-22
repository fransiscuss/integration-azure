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

module "integration" {
  source      = "../../modules/integration"
  spec        = local.spec
  environment = var.environment
  platform    = module.platform
  artifacts = {
    facade = var.facade_artifact_url
  }
}
