# Production environment composition

Deploys the shared platform resources plus one sample facade connector instance in the
`prd` environment.

## Usage

```bash
terraform init
terraform plan -var="deployer_object_id=$AZURE_OBJECT_ID"
terraform apply
```

## Notes

- This environment uses local Terraform state by default. Add a `backend.tf` before using
  in a team or CI pipeline.
- Replace `facade_artifact_url` with a real published artifact URL before applying.
