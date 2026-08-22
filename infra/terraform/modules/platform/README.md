# Platform module

Shared Azure estate for one environment of the integration platform.

## Resources

- Resource group
- Flex Consumption service plan (`FC1`)
- Storage account (payloads, config blobs, Function App state)
- Service Bus namespace
- Serverless Cosmos DB account + SQL database
- Log Analytics workspace + Application Insights
- Key Vault (RBAC authorization)

## Usage

```hcl
module "platform" {
  source      = "../../modules/platform"
  environment = "dev"
  location    = "southeastasia"
}
```

## Outputs

All resource IDs, names, and endpoints needed by the `connector-app` module and the integration composition layer.
