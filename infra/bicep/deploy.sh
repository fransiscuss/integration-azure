#!/bin/bash
set -e

LOCATION="${LOCATION:-southeastasia}"
RG="${RG:-rg-integration-bicep-dev}"

echo "Creating resource group $RG in $LOCATION"
az group create --name "$RG" --location "$LOCATION" --output none

echo "Deploying Bicep sample"
az deployment group create \
  --resource-group "$RG" \
  --template-file "$(dirname "$0")/main.bicep" \
  --parameters location="$LOCATION"

echo "Done"
