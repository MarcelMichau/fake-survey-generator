extension 'br:mcr.microsoft.com/bicep/extensions/microsoftgraph/v1.0:1.0.0'

@description('Filled in by Aspire for every Bicep deployment.')
param location string = resourceGroup().location
@description('Short application name; the API is registered as <appName>-api-<environmentName>.')
param appName string
param environmentName string
@description('JSON array of { scope, appRole } from the modules\' permission constants (scope and app role values must differ).')
param permissions string
@description('JSON array of the modules\' user roles, app roles assigned to users (values must differ from every scope and app role).')
param userRoles string = '[]'
@description('Dev only: the API container app name, for the docs client redirect URI. Empty = no docs client.')
param apiAppName string = ''
@description('Dev only: the Container Apps environment default domain.')
param containerAppsDomain string = ''

var apiUniqueName = '${appName}-api-${environmentName}'
var docsUniqueName = '${appName}-docs-${environmentName}'
var uiUniqueName = '${appName}-ui-${environmentName}'
var deployDocsClient = !empty(apiAppName)
var permissionList = json(permissions)

var scopes = [for p in permissionList: {
  id: guid(apiUniqueName, 'scope', p.scope)
  value: p.scope
  type: 'User'
  isEnabled: true
  adminConsentDisplayName: p.scope
  adminConsentDescription: 'Allows ${p.scope} on behalf of the signed-in user.'
  userConsentDisplayName: p.scope
  userConsentDescription: 'Allows ${p.scope} on your behalf.'
}]
var appRoles = [for p in permissionList: {
  id: guid(apiUniqueName, 'role', p.appRole)
  value: p.appRole
  displayName: p.appRole
  description: 'Allows ${p.scope} for a service.'
  allowedMemberTypes: ['Application']
  isEnabled: true
}]
var userAppRoles = [for role in json(userRoles): {
  id: guid(apiUniqueName, 'userRole', string(role))
  value: role
  displayName: role
  description: 'Assigned to users who may act as ${role}.'
  allowedMemberTypes: ['User']
  isEnabled: true
}]

resource api 'Microsoft.Graph/applications@v1.0' = {
  uniqueName: apiUniqueName
  displayName: '${appName} API (${environmentName})'
  signInAudience: 'AzureADMyOrg'
  identifierUris: ['api://${apiUniqueName}']
  api: {
    requestedAccessTokenVersion: 2
    oauth2PermissionScopes: scopes
  }
  appRoles: concat(appRoles, userAppRoles)
  optionalClaims: {
    accessToken: [
      {
        name: 'email'
        essential: false
      }
    ]
  }
}

resource apiPrincipal 'Microsoft.Graph/servicePrincipals@v1.0' = {
  appId: api.appId
}

resource docs 'Microsoft.Graph/applications@v1.0' = if (deployDocsClient) {
  uniqueName: docsUniqueName
  displayName: '${appName} API docs (${environmentName})'
  signInAudience: 'AzureADMyOrg'
  spa: {
    redirectUris: ['https://${apiAppName}.${containerAppsDomain}/scalar/']
  }
}

resource docsPrincipal 'Microsoft.Graph/servicePrincipals@v1.0' = if (deployDocsClient) {
  appId: docs!.appId
}

resource ui 'Microsoft.Graph/applications@v1.0' = if (deployDocsClient) {
  uniqueName: uiUniqueName
  displayName: '${appName} UI (${environmentName})'
  signInAudience: 'AzureADMyOrg'
  spa: {
    redirectUris: ['https://${apiAppName}.${containerAppsDomain}/']
  }
}

resource uiPrincipal 'Microsoft.Graph/servicePrincipals@v1.0' = if (deployDocsClient) {
  appId: ui!.appId
}

output tenantId string = tenant().tenantId
output apiClientId string = api.appId
output audience string = api.appId
output identifierUri string = 'api://${apiUniqueName}'
output scopes string = string(scopes)
output docsClientId string = deployDocsClient ? docs!.appId : ''
output uiClientId string = deployDocsClient ? ui!.appId : ''
output location string = location
