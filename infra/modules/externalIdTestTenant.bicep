@description('Initial tenant subdomain, 1–26 alphanumeric characters. Check global availability before creation.')
@minLength(1)
@maxLength(26)
param name string

param location string
param countryCode string
param tags object

// This creates a separate customer directory and its Azure billing link, not an app registration.
resource tenant 'Microsoft.AzureActiveDirectory/ciamDirectories@2023-05-17-preview' = {
  // The schema's length limit applies to the prefix. Azure preflight requires the full domain.
  #disable-next-line BCP335
  name: '${name}.onmicrosoft.com'
  location: location
  tags: tags
  sku: {
    // Azure preflight requires Base for new tenants with this API version.
    name: 'Base'
    tier: 'A0'
  }
  properties: {
    createTenantProperties: {
      displayName: 'Fake Survey Generator External ID Test'
      countryCode: countryCode
    }
  }
}

output id string = tenant.id
output tenantId string = tenant.properties.tenantId
