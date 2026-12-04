// Standalone experiment: deliberately not referenced by main.bicep or azure.yaml.
// Read docs/entra-external-id-test.md before enabling; deployment needs separate approval.
targetScope = 'subscription'

param environment string = 'dev'
param applicationName string = 'fake-survey-generator'

@description('Explicit opt-in after subscription-offer eligibility and deployment approval are confirmed.')
param deployExternalIdTestTenant bool = false

@description('External ID data geography, independent of the FSG resource group location. Immutable after creation.')
@allowed([
  'United States'
  'Europe'
  'Asia Pacific'
  'Australia'
])
param externalIdLocation string = 'Europe'

@description('Two-letter country code supported in the chosen External ID geography. Confirm the Microsoft data-location table first.')
@minLength(2)
@maxLength(2)
param externalIdCountryCode string

var abbrs = loadJsonContent('abbreviations.json')

resource fakeSurveyGeneratorResourceGroup 'Microsoft.Resources/resourceGroups@2025-04-01' existing = {
  name: '${abbrs.resourcesResourceGroups}${applicationName}'
}

// 24 alphanumeric characters; stable for this subscription and resource group.
var tenantName = 'fsgciamtest${uniqueString(fakeSurveyGeneratorResourceGroup.id)}'

module externalIdTestTenant 'modules/externalIdTestTenant.bicep' = if (deployExternalIdTestTenant) {
  name: 'externalIdTestTenant'
  scope: fakeSurveyGeneratorResourceGroup
  params: {
    name: tenantName
    location: externalIdLocation
    countryCode: externalIdCountryCode
    tags: {
      'azd-env-name': environment
      purpose: 'external-id-test'
    }
  }
}

output EXTERNAL_ID_TEST_TENANT_NAME string = tenantName
output EXTERNAL_ID_TEST_RESOURCE_ID string = deployExternalIdTestTenant ? externalIdTestTenant!.outputs.id : ''
output EXTERNAL_ID_TEST_TENANT_ID string = deployExternalIdTestTenant ? externalIdTestTenant!.outputs.tenantId : ''
