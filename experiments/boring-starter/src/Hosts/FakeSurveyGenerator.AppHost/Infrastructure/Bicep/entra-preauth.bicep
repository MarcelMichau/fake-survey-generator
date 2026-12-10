extension 'br:mcr.microsoft.com/bicep/extensions/microsoftgraph/v1.0:1.0.0'

@description('Filled in by Aspire for every Bicep deployment.')
param location string = resourceGroup().location
param appName string
param environmentName string
@description('JSON array of the API\'s oauth2PermissionScopes (entra.bicep\'s scopes output).')
param scopes string
param docsClientId string
param uiClientId string

var apiUniqueName = '${appName}-api-${environmentName}'
var scopeList = json(scopes)

resource api 'Microsoft.Graph/applications@v1.0' = {
  uniqueName: apiUniqueName
  displayName: '${appName} API (${environmentName})'
  api: {
    requestedAccessTokenVersion: 2
    oauth2PermissionScopes: scopeList
    preAuthorizedApplications: [
      {
        appId: docsClientId
        delegatedPermissionIds: [for s in scopeList: s.id]
      }
      {
        appId: uiClientId
        delegatedPermissionIds: [for s in filter(scopeList, s => !contains(s.value, '.Audit.')): s.id]
      }
    ]
  }
}

output location string = location
