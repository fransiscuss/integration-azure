# Bicep parity sample

This directory contains a minimal Bicep sample that deploys a single .NET 10 isolated
Function App on a Flex Consumption plan, plus a storage account.

It is intentionally feature-lagging behind the Terraform modules in `infra/terraform/`.
Use Terraform for real deployments; use this sample only if your organization requires
Bicep.

## Usage

```bash
export LOCATION=southeastasia
export RG=rg-integration-bicep-dev
bash infra/bicep/deploy.sh
```
