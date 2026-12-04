# External ID test tenant experiment

Status: prepared for review, **not deployed**. Subscription-offer eligibility must be confirmed before any deployment. See [the official-source investigation](entra-external-id-research.md) for the supported API, permissions, billing uncertainty and directory lifecycle.

## Deployment boundary

`infra/external-id-test.bicep` is a standalone subscription-scoped entry point. It uses the same `abbreviations.json`, application name and resource-group naming convention as `infra/main.bicep`, but references the group as **existing**. The checked-in defaults target `rg-fake-survey-generator` in the subscription selected by the operator. The actual subscription ID is supplied to the existing pipeline through `AZURE_SUBSCRIPTION_ID`; it is not checked into this experiment. Azure CLI was not signed in during preparation, so neither the ID nor the offer was verified against Azure.

The resource-group-scoped module creates a customer External ID directory through `Microsoft.AzureActiveDirectory/ciamDirectories@2023-05-17-preview`, with `Standard`/`A0` and `createTenantProperties`. This is a separate Microsoft Entra directory linked to an Azure billing resource, not an ordinary application resource. It does not configure FSG authentication, register an app, create a user flow, migrate users or touch Auth0.

Neither `azure.yaml` nor `infra/main.bicep` references this entry point. It is outside the normal azd deployment stack to avoid coupling directory deletion or unlinking to routine application infrastructure changes. It also defaults `deployExternalIdTestTenant` to `false`. Merely merging the files does not create the tenant. Do not add this module to routine provisioning while the experiment remains unapproved.

The template generates a stable 24-character alphanumeric initial subdomain (`fsgciamtest` plus a hash of the existing resource-group ID). The resource ID includes the selected subscription. Confirm the generated name is globally available; a hash does not reserve a name. Preserve the original subscription, group and name when operating on an existing experiment. Changing them can create a different directory. The display name explicitly identifies the directory as a test.

## Prerequisites before requesting deployment approval

1. Confirm the existing subscription ID and exact Visual Studio Enterprise offer with its owner. Obtain Microsoft confirmation that this offer can link External ID **without** changing its offer, credits, payment method or spending limit. The free core MAU allowance does not establish offer eligibility or credit coverage. Stop if a portal or API requires conversion, payment details or spending-limit removal.
2. Confirm the operator's tenant-creation permissions and Azure resource/deployment permissions. Use an authorized interactive operator for the first experiment; existing pipeline managed identities/service connections are not assumed to support directory creation. Do not grant new roles in CI as part of this experiment.
3. Select and approve the two-letter country code compatible with **Europe** from Microsoft's current data-location documentation. The standalone template defaults to Europe regardless of the FSG resource group's South Africa North region. Review immutability and any geography limitations of the preview API.
4. Confirm `Microsoft.AzureActiveDirectory` provider registration and tenant-name availability using read-only checks. Registration itself is a cloud change and requires the separately approved deployment procedure if missing. Do not use a create request as an eligibility test.
5. Review the exact selected subscription, existing group, generated tenant name, parameters and planned resource. Request explicit deployment approval. This PR does not authorize creation, subscription changes, billing changes or deletion.

## Test from your local Azure CLI

From the repository root, sign in with an authorized user in the workforce tenant that owns the existing FSG subscription. Set the subscription ID and the two-letter country code that applies to the tenant. The example uses France (`FR`).

```sh
az login
FSG_SUBSCRIPTION_ID='<existing FSG subscription ID>'
FSG_EXTERNAL_ID_COUNTRY_CODE='FR'

az deployment sub create \
  --subscription "$FSG_SUBSCRIPTION_ID" \
  --name fsg-external-id-test \
  --location westeurope \
  --template-file infra/external-id-test.bicep \
  --parameters deployExternalIdTestTenant=true \
    externalIdCountryCode="$FSG_EXTERNAL_ID_COUNTRY_CODE"
```

To preview first, use `az deployment sub what-if` with the same arguments. A preview doesn't create the tenant or prove offer eligibility. The `create` command provisions the directory and its Azure billing link. The template defaults to the **Europe** tenant geography and targets the existing `rg-fake-survey-generator`. The CLI's `--location westeurope` sets the location for ARM deployment metadata. [Subscription deployments](https://learn.microsoft.com/en-us/azure/azure-resource-manager/bicep/deploy-to-subscription).

## Local validation without Azure access

```sh
az bicep build --file infra/external-id-test.bicep --outfile /tmp/fsg-external-id-test.json
az bicep build --file infra/main.bicep --outfile /tmp/fsg-main.json
python3 .azdo/tests/test_pipeline.py
git diff --check
```

Compilation checks Bicep syntax and published resource types. It does not prove offer eligibility, permissions, global name availability, geography acceptance or successful tenant creation. No ARM validation, what-if, deployment or cloud mutation was performed. Bicep CLI 0.49.2 compiles the experiment without diagnostics; the existing main template reports its pre-existing AzPowerShell 14.4 recommendation in `modules/sql.bicep`.

The existing application Azure Pipeline gates candidate publication and infrastructure/database/application deployment on `Build.SourceBranch == refs/heads/main`; PR runs skip them. GitHub Actions runs CodeQL only. Both existing workflows remain unchanged. All 16 application pipeline tests pass. Hosted service configuration outside the repo was not inspected.

## After an approved creation

Record the output directory ID, Azure resource ID, initial domain and responsible administrators. Verify administrative access and billing linkage. Configure any future sample app, redirect URLs, user flow, identity providers and branding inside the test directory as separately scoped work. FSG continues to use Auth0.

Treat teardown as a separate approved directory operation. Removing a file, disabling the flag or deleting the Azure link is not a verified directory deletion procedure. Follow Microsoft's external-tenant deletion checklist, remove dependent tenant objects as required, and verify both directory and billing-link state. Do not delete the existing FSG resource group to clean up this experiment.
