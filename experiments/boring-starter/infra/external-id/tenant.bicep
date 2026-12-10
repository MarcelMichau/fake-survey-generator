@minLength(1)
@maxLength(26)
param name string

param location string
param countryCode string
param displayName string
param tags object

resource tenant 'Microsoft.AzureActiveDirectory/ciamDirectories@2023-05-17-preview' = {
  #disable-next-line BCP335
  name: '${name}.onmicrosoft.com'
  location: location
  tags: tags
  sku: {
    name: 'Base'
    tier: 'A0'
  }
  properties: {
    createTenantProperties: {
      displayName: displayName
      countryCode: countryCode
    }
  }
}

output id string = tenant.id
output tenantId string = tenant.properties.tenantId
