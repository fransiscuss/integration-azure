# Integration module

Generic composition layer that reads an `integrations/*.yaml` file and instantiates the
per-connector Terraform modules for the connectors listed in `flow:`.

## Usage

```hcl
locals {
  spec = yamldecode(file("${path.module}/../../../../integrations/sample-facade.yaml"))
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
```

## Notes

- Only flow entries whose `env:` list contains the requested environment are deployed.
- Each connector instance gets a unique Function App name:
  `func-{integration-name}-{connector}-{environment}`.
- `route_queue_ids` for the `subscription` connector is left empty by default; wire it up
  once queue outputs are exposed by the downstream connector modules.
