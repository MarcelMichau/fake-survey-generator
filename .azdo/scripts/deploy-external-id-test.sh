#!/usr/bin/env bash
# Uses the authorized operator's delegated login on a dedicated self-hosted agent.
set -euo pipefail

fail() { echo "$1" >&2; exit 1; }

[[ "${BUILD_REASON:-}" == Manual ]] || fail 'Only a manually queued run can deploy the test tenant.'
[[ "${EXTERNAL_ID_DEPLOY_APPROVED:-false}" =~ ^[Tt]rue$ ]] || fail 'Explicit deployment approval is required.'
[[ "${EXTERNAL_ID_OFFER_CONFIRMED:-false}" =~ ^[Tt]rue$ ]] || fail 'Confirm offer compatibility without billing or spending-limit changes first.'
[[ "${AZURE_SUBSCRIPTION_ID:-}" =~ ^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$ ]] || fail 'Set AZURE_SUBSCRIPTION_ID to the existing FSG subscription ID.'
[[ "${EXTERNAL_ID_COUNTRY_CODE:-}" =~ ^[A-Z]{2}$ ]] || fail 'Provide the approved uppercase two-letter tenant country code compatible with Europe.'

accountType=$(az account show --subscription "$AZURE_SUBSCRIPTION_ID" --query user.type -o tsv)
[[ "$accountType" == user ]] || fail 'Tenant creation requires an authorized delegated user login; app-only service connections are not used.'
accountState=$(az account show --subscription "$AZURE_SUBSCRIPTION_ID" --query state -o tsv)
[[ "$accountState" == Enabled ]] || fail 'The existing subscription must be enabled.'
resourceGroup=$(az group show --subscription "$AZURE_SUBSCRIPTION_ID" --name rg-fake-survey-generator --query name -o tsv)
[[ "$resourceGroup" == rg-fake-survey-generator ]] || fail 'The existing FSG resource group was not found.'
registration=$(az provider show --subscription "$AZURE_SUBSCRIPTION_ID" --namespace Microsoft.AzureActiveDirectory --query registrationState -o tsv)
[[ "$registration" == Registered ]] || fail 'Provider registration is missing; obtain approval separately. This pipeline does not register providers.'

# westeurope stores subscription deployment metadata; Europe is the directory data geography.
# Subscription deployments are incremental. No azd stack, resource-group creation or billing changes.
az deployment sub create \
  --subscription "$AZURE_SUBSCRIPTION_ID" \
  --name fsg-external-id-test \
  --location westeurope \
  --template-file infra/external-id-test.bicep \
  --parameters environment=dev applicationName=fake-survey-generator \
    deployExternalIdTestTenant=true externalIdLocation=Europe \
    externalIdCountryCode="$EXTERNAL_ID_COUNTRY_CODE" \
  --query properties.outputs -o json
