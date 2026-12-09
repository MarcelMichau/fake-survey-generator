
param location string = resourceGroup().location
param environmentName string
param definition string
param appInsightsId string
param workspaceId string
param serviceBusName string
param sqlServerName string
param sqlDatabaseName string

var serialized = reduce(
  items({
    __APPINSIGHTS_ID__: appInsightsId
    __WORKSPACE_ID__: workspaceId
    __SUBSCRIPTION__: subscription().subscriptionId
    __RESOURCE_GROUP__: resourceGroup().name
    __SERVICE_BUS__: serviceBusName
    __SQL_DATABASE__: '${sqlServerName}/${sqlDatabaseName}'
  }),
  definition,
  (text, placeholder) => replace(string(text), placeholder.key, placeholder.value))

resource dashboard 'Microsoft.Dashboard/dashboards@2026-09-01' = {
  name: 'overview-${environmentName}'
  location: location
  properties: {}
}

resource model 'Microsoft.Dashboard/dashboards/dashboardDefinitions@2026-09-01' = {
  parent: dashboard
  name: 'default'
  properties: {
    serializedData: serialized
  }
}
