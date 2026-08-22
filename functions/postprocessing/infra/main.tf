module "connector_app" {
  source = "../../../infra/terraform/modules/connector-app"

  name                           = var.name
  resource_group_name            = var.resource_group_name
  location                       = var.location
  service_plan_id                = var.function_app_plan_id
  storage_account_name           = var.storage_account_name
  storage_account_id             = var.storage_account_id
  app_insights_connection_string = var.app_insights_connection_string
  artifact_url                   = var.artifact_url
  app_settings = merge({
    FUNCTIONS_WORKER_RUNTIME  = "dotnet-isolated"
    WEBSITE_RUN_FROM_PACKAGE  = var.artifact_url
    COSMOSDB_DATABASE         = var.cosmos_database_name
    COSMOSDB_LEDGER_CONTAINER = var.ledger_container_name
  }, var.app_settings)
  tags = var.tags
}

# No RBAC here: every grant is scoped to a pipeline-level resource (trigger/output queues,
# source and output containers, ledger container, Key Vault secret) that this module does
# not declare, so the assignments belong to the composition layer that owns those resources —
# same split as functions/facade/infra/main.tf. The principal id output is the hook for that.
