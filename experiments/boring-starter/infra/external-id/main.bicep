targetScope = 'subscription'

param environmentName string = 'dev'

@allowed([
  'United States'
  'Europe'
  'Asia Pacific'
  'Australia'
])
param dataLocation string = 'Europe'

@minLength(2)
@maxLength(2)
param countryCode string = 'ZA'

param resourceGroupLocation string = 'southafricanorth'

resource identityGroup 'Microsoft.Resources/resourceGroups@2025-04-01' = {
  name: 'rg-fakesurveygenerator-${environmentName}-identity'
  location: resourceGroupLocation
  tags: {
    environment: environmentName
    purpose: 'external-id'
  }
}

var tenantPrefix = 'fsgexp${environmentName}${uniqueString(subscription().id, environmentName)}'

module tenant 'tenant.bicep' = {
  name: 'external-id-tenant'
  scope: identityGroup
  params: {
    name: tenantPrefix
    location: dataLocation
    countryCode: countryCode
    displayName: 'Fake Survey Generator ${environmentName}'
    tags: {
      environment: environmentName
    }
  }
}

output resourceGroup string = identityGroup.name
output domain string = '${tenantPrefix}.onmicrosoft.com'
output tenantResourceId string = tenant.outputs.id
output tenantId string = tenant.outputs.tenantId
