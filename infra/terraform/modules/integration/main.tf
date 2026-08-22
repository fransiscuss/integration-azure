terraform {
  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.0"
    }
  }
}

locals {
  enabled = contains(var.spec.env, var.environment)
  flow    = local.enabled ? var.spec.flow : []
  common_tags = merge({
    integration = var.spec.name
    environment = var.environment
  }, var.tags)
}

module "publish" {
  source = "../../../../functions/publish/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "publish"
  }

  name                           = "func-${var.spec.name}-publish-${var.environment}"
  resource_group_name            = var.platform.resource_group_name
  location                       = var.platform.location
  function_app_plan_id           = var.platform.function_app_plan_id
  storage_account_name           = var.platform.storage_account_name
  storage_account_id             = var.platform.storage_account_id
  app_insights_connection_string = var.platform.app_insights_connection_string
  artifact_url                   = lookup(var.artifacts, "publish", "https://example.com/publish.zip")
  lock_container_name            = lookup(lookup(each.value, "settings", {}), "lock_container_name", "publish-locks")
  app_settings                   = lookup(each.value, "settings", {})
  tags                           = local.common_tags
}

module "preprocessing" {
  source = "../../../../functions/preprocessing/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "preprocessing"
  }

  name                                 = "func-${var.spec.name}-preprocessing-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "preprocessing", "https://example.com/preprocessing.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  key_vault_id                         = var.platform.key_vault_id
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "preprocessing-in")
  output_queue_name                    = lookup(lookup(each.value, "settings", {}), "output_queue_name", "preprocessing-out")
  input_container_name                 = lookup(lookup(each.value, "settings", {}), "input_container_name", "inbound")
  output_container_name                = lookup(lookup(each.value, "settings", {}), "output_container_name", "cleartext")
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "subscription" {
  source = "../../../../functions/subscription/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "subscription"
  }

  name                                 = "func-${var.spec.name}-subscription-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "subscription", "https://example.com/subscription.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = var.platform.cosmos_account_name
  cosmos_endpoint                      = var.platform.cosmos_endpoint
  cosmos_database_name                 = var.platform.cosmos_database_name
  ledger_container_name                = lookup(lookup(each.value, "settings", {}), "ledger_container_name", "pipeline")
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "subscription-in")
  route_queue_ids                      = lookup(lookup(each.value, "settings", {}), "route_queue_ids", {})
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "decompress" {
  source = "../../../../functions/decompress/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "decompress"
  }

  name                                 = "func-${var.spec.name}-decompress-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "decompress", "https://example.com/decompress.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "decompress-in")
  output_queue_name                    = lookup(lookup(each.value, "settings", {}), "output_queue_name", "decompress-out")
  temp_container_name                  = lookup(lookup(each.value, "settings", {}), "temp_container_name", "decompressed-temp")
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "transformation" {
  source = "../../../../functions/transformation/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "transformation"
  }

  name                           = "func-${var.spec.name}-transformation-${var.environment}"
  resource_group_name            = var.platform.resource_group_name
  location                       = var.platform.location
  function_app_plan_id           = var.platform.function_app_plan_id
  storage_account_name           = var.platform.storage_account_name
  storage_account_id             = var.platform.storage_account_id
  app_insights_connection_string = var.platform.app_insights_connection_string
  artifact_url                   = lookup(var.artifacts, "transformation", "https://example.com/transformation.zip")
  servicebus_namespace_id        = var.platform.servicebus_namespace_id
  input_queue_name               = lookup(lookup(each.value, "settings", {}), "input_queue_name", "transformation-in")
  app_settings                   = lookup(each.value, "settings", {})
  tags                           = local.common_tags
}

module "compress" {
  source = "../../../../functions/compress/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "compress"
  }

  name                                 = "func-${var.spec.name}-compress-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "compress", "https://example.com/compress.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "compress-in")
  output_queue_name                    = lookup(lookup(each.value, "settings", {}), "output_queue_name", "compress-out")
  output_container_name                = lookup(lookup(each.value, "settings", {}), "output_container_name", "compressed")
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "postprocessing" {
  source = "../../../../functions/postprocessing/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "postprocessing"
  }

  name                           = "func-${var.spec.name}-postprocessing-${var.environment}"
  resource_group_name            = var.platform.resource_group_name
  location                       = var.platform.location
  function_app_plan_id           = var.platform.function_app_plan_id
  storage_account_name           = var.platform.storage_account_name
  storage_account_id             = var.platform.storage_account_id
  app_insights_connection_string = var.platform.app_insights_connection_string
  artifact_url                   = lookup(var.artifacts, "postprocessing", "https://example.com/postprocessing.zip")
  cosmos_database_name           = var.platform.cosmos_database_name
  ledger_container_name          = lookup(lookup(each.value, "settings", {}), "ledger_container_name", "ledger")
  app_settings                   = lookup(each.value, "settings", {})
  tags                           = local.common_tags
}

module "delivery" {
  source = "../../../../functions/delivery/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "delivery"
  }

  name                                 = "func-${var.spec.name}-delivery-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "delivery", "https://example.com/delivery.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = var.platform.cosmos_account_name
  cosmos_endpoint                      = var.platform.cosmos_endpoint
  cosmos_database_name                 = var.platform.cosmos_database_name
  ledger_container_name                = lookup(lookup(each.value, "settings", {}), "ledger_container_name", "pipeline")
  key_vault_id                         = var.platform.key_vault_id
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "delivery-in")
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "sender" {
  source = "../../../../functions/sender/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "sender"
  }

  name                                 = "func-${var.spec.name}-sender-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "sender", "https://example.com/sender.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = var.platform.cosmos_account_name
  cosmos_endpoint                      = var.platform.cosmos_endpoint
  cosmos_database_name                 = var.platform.cosmos_database_name
  ledger_container_name                = lookup(lookup(each.value, "settings", {}), "ledger_container_name", "pipeline")
  key_vault_id                         = var.platform.key_vault_id
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "sender-in")
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "sequence" {
  source = "../../../../functions/sequence/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "sequence"
  }

  name                                 = "func-${var.spec.name}-sequence-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "sequence", "https://example.com/sequence.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = var.platform.cosmos_account_name
  cosmos_endpoint                      = var.platform.cosmos_endpoint
  cosmos_database_name                 = var.platform.cosmos_database_name
  ledger_container_name                = lookup(lookup(each.value, "settings", {}), "ledger_container_name", "pipeline")
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "sequence-in")
  output_queue_name                    = lookup(lookup(each.value, "settings", {}), "output_queue_name", "sequence-out")
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "apidelivery" {
  source = "../../../../functions/apidelivery/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "apidelivery"
  }

  name                           = "func-${var.spec.name}-apidelivery-${var.environment}"
  resource_group_name            = var.platform.resource_group_name
  location                       = var.platform.location
  function_app_plan_id           = var.platform.function_app_plan_id
  storage_account_name           = var.platform.storage_account_name
  storage_account_id             = var.platform.storage_account_id
  app_insights_connection_string = var.platform.app_insights_connection_string
  artifact_url                   = lookup(var.artifacts, "apidelivery", "https://example.com/apidelivery.zip")
  cosmos_account_name            = var.platform.cosmos_account_name
  cosmos_endpoint                = var.platform.cosmos_endpoint
  cosmos_database_name           = var.platform.cosmos_database_name
  ledger_container_name          = lookup(lookup(each.value, "settings", {}), "ledger_container_name", "pipeline")
  key_vault_id                   = var.platform.key_vault_id
  app_settings                   = lookup(each.value, "settings", {})
  tags                           = local.common_tags
}

module "webhookdelivery" {
  source = "../../../../functions/webhookdelivery/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "webhookdelivery"
  }

  name                                 = "func-${var.spec.name}-webhookdelivery-${var.environment}"
  resource_group_name                  = var.platform.resource_group_name
  location                             = var.platform.location
  function_app_plan_id                 = var.platform.function_app_plan_id
  storage_account_name                 = var.platform.storage_account_name
  storage_account_id                   = var.platform.storage_account_id
  app_insights_connection_string       = var.platform.app_insights_connection_string
  artifact_url                         = lookup(var.artifacts, "webhookdelivery", "https://example.com/webhookdelivery.zip")
  servicebus_namespace_id              = var.platform.servicebus_namespace_id
  servicebus_fully_qualified_namespace = var.platform.servicebus_fully_qualified_namespace
  cosmos_account_name                  = var.platform.cosmos_account_name
  cosmos_endpoint                      = var.platform.cosmos_endpoint
  cosmos_database_name                 = var.platform.cosmos_database_name
  ledger_container_name                = lookup(lookup(each.value, "settings", {}), "ledger_container_name", "pipeline")
  key_vault_id                         = var.platform.key_vault_id
  input_queue_name                     = lookup(lookup(each.value, "settings", {}), "input_queue_name", "webhookdelivery-in")
  app_settings                         = lookup(each.value, "settings", {})
  tags                                 = local.common_tags
}

module "facade" {
  source = "../../../../functions/facade/infra"
  for_each = {
    for idx, f in local.flow : idx => f
    if f.connector == "facade"
  }

  name                           = "func-${var.spec.name}-facade-${var.environment}"
  resource_group_name            = var.platform.resource_group_name
  location                       = var.platform.location
  function_app_plan_id           = var.platform.function_app_plan_id
  storage_account_name           = var.platform.storage_account_name
  storage_account_id             = var.platform.storage_account_id
  app_insights_connection_string = var.platform.app_insights_connection_string
  artifact_url                   = lookup(var.artifacts, "facade", "https://example.com/facade.zip")
  config_container_name          = var.platform.config_container_name
  cosmos_account_name            = var.platform.cosmos_account_name
  cosmos_database_name           = var.platform.cosmos_database_name
  app_settings                   = lookup(each.value, "settings", {})
  tags                           = local.common_tags
}
