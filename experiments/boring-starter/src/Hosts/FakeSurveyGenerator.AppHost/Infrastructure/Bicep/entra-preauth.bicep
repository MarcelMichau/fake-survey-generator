extension 'br:mcr.microsoft.com/bicep/extensions/microsoftgraph/v1.0:1.0.0'

@description('Filled in by Aspire for every Bicep deployment.')
param location string = resourceGroup().location
param appName string
param environmentName string
@description('JSON array of the API\'s oauth2PermissionScopes (entra.bicep\'s scopes output).')
param scopes string
@description('The docs client, pre-authorized for every scope. Empty = no docs client.')
param docsClientId string = ''
@description('JSON array of { appId, scopes } from the AppHost\'s Entra:PreAuthorizedClients; each client is pre-authorized for its scope values only.')
param clients string = '[]'
@description('The workforce UI client, pre-authorized for every scope except audit ones. Empty = no UI client.')
param uiClientId string = ''

var apiUniqueName = '${appName}-api-${environmentName}'
var scopeList = json(scopes)
var docsClient = empty(docsClientId) ? [] : [
  {
    appId: docsClientId
    delegatedPermissionIds: map(scopeList, s => s.id)
  }
]
var uiClient = empty(uiClientId) ? [] : [
  {
    appId: uiClientId
    delegatedPermissionIds: map(filter(scopeList, s => !contains(s.value, '.Audit.')), s => s.id)
  }
]
var configuredClients = map(json(clients), c => {
  appId: c.appId
  delegatedPermissionIds: map(c.scopes, value => guid(apiUniqueName, 'scope', value))
})

resource api 'Microsoft.Graph/applications@v1.0' = {
  uniqueName: apiUniqueName
  displayName: '${appName} API (${environmentName})'
  api: {
    requestedAccessTokenVersion: 2
    oauth2PermissionScopes: scopeList
    preAuthorizedApplications: concat(docsClient, uiClient, configuredClients)
  }
}

output location string = location
