
param location string = resourceGroup().location

@description('dev or prod: severities, and the prod-only alerts (#3 latency, #8 SQL pressure).')
@allowed([ 'dev', 'prod' ])
param environmentName string

param workspaceId string
param appInsightsId string
param serviceBusName string
param sqlServerName string
param sqlDatabaseName string

@description('The API\'s Application Insights cloud role name (its Aspire resource name).')
param apiRoleName string

@description('The smoke-test job\'s name (alert #1); every other job is covered by alert #6.')
param smokeTestJobName string

@description('Comma-separated email addresses for the action group; empty means no email receiver.')
param alertEmails string = ''

@description('Prod: a webhook (e.g. an incident tool) for the action group; empty means none.')
param alertWebhookUrl string = ''

@description('Alert #9: daily billable ingestion in MB above which to alert (a string: Aspire passes template parameters as strings).')
param ingestionThresholdMb string

var prod = environmentName == 'prod'
var runbooks = 'docs/runbooks.md'
var emails = filter(map(split(alertEmails, ','), e => trim(e)), e => !empty(e))

resource serviceBus 'Microsoft.ServiceBus/namespaces@2024-01-01' existing = {
  name: serviceBusName
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01' existing = {
  name: sqlServerName

  resource master 'databases' existing = {
    name: 'master'
  }

  resource database 'databases' existing = {
    name: sqlDatabaseName
  }
}


resource sqlAuditLogs 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'audit'
  scope: sqlServer::master
  properties: {
    workspaceId: workspaceId
    logs: [ { category: 'SQLSecurityAuditEvents', enabled: true } ]
  }
}

resource sqlAuditing 'Microsoft.Sql/servers/auditingSettings@2023-08-01' = {
  parent: sqlServer
  name: 'default'
  properties: {
    state: 'Enabled'
    isAzureMonitorTargetEnabled: true
  }
  dependsOn: [ sqlAuditLogs ]
}


resource actionGroup 'Microsoft.Insights/actionGroups@2024-10-01-preview' = {
  name: 'alerts-${environmentName}'
  location: 'global'
  properties: {
    groupShortName: 'alerts-${take(environmentName, 5)}'
    enabled: true
    emailReceivers: [for (email, i) in emails: {
      name: 'email-${i}'
      emailAddress: email
      useCommonAlertSchema: true
    }]
    webhookReceivers: prod && !empty(alertWebhookUrl) ? [
      {
        name: 'webhook'
        serviceUri: alertWebhookUrl
        useCommonAlertSchema: true
      }
    ] : []
  }
}


var jobFailed = 'ContainerAppSystemLogs_CL | where Reason_s in ("BackoffLimitExceeded", "DeadlineExceeded")'

var logAlerts = [
  {
    name: 'smoke-test-failed'
    title: 'Smoke test failed'
    severity: prod ? 1 : 3
    scope: workspaceId
    query: '${jobFailed} and JobName_s == "${smokeTestJobName}" | summarize value = count()'
    dimensions: []
    threshold: 0
    window: 'PT10M'
    frequency: 'PT5M'
    prodOnly: false
  }
  {
    name: 'api-server-errors'
    title: 'API server errors'
    severity: prod ? 2 : 3
    scope: appInsightsId
    query: 'requests | where cloud_RoleName == "${apiRoleName}" | summarize total = sum(itemCount), failed = sumif(itemCount, toint(resultCode) >= 500) | where total > 0 | extend value = 100.0 * failed / total'
    dimensions: []
    threshold: 1
    window: 'PT5M'
    frequency: 'PT5M'
    prodOnly: false
  }
  {
    name: 'api-latency'
    title: 'API latency'
    severity: 3
    scope: appInsightsId
    query: 'requests | where cloud_RoleName == "${apiRoleName}" | summarize value = percentile(duration, 95)'
    dimensions: []
    threshold: 1000
    window: 'PT15M'
    frequency: 'PT5M'
    prodOnly: true
  }
  {
    name: 'outbox-stuck'
    title: 'Outbox stuck'
    severity: prod ? 2 : 3
    scope: appInsightsId
    query: 'customMetrics | where name == "fakesurveygenerator.outbox.oldest_pending_age" | extend module = tostring(customDimensions.module) | summarize value = min(valueMin) by module'
    dimensions: [ 'module' ]
    threshold: 120
    window: 'PT5M'
    frequency: 'PT5M'
    prodOnly: false
  }
  {
    name: 'job-failed'
    title: 'Job failed'
    severity: prod ? 2 : 3
    scope: workspaceId
    query: '${jobFailed} and JobName_s != "${smokeTestJobName}" | summarize value = count() by JobName_s'
    dimensions: [ 'JobName_s' ]
    threshold: 0
    window: 'PT10M'
    frequency: 'PT5M'
    prodOnly: false
  }
  {
    name: 'crash-loop'
    title: 'Crash loop'
    severity: prod ? 2 : 3
    scope: workspaceId
    query: 'ContainerAppSystemLogs_CL | where ContainerAppName_s != "" and Reason_s == "ContainerTerminated" and Log_s !has "exit code \'0\'" | summarize value = count() by ContainerAppName_s'
    dimensions: [ 'ContainerAppName_s' ]
    threshold: 3
    window: 'PT15M'
    frequency: 'PT5M'
    prodOnly: false
  }
  {
    name: 'ingestion-volume'
    title: 'Ingestion volume'
    severity: 3
    scope: workspaceId
    query: 'Usage | where IsBillable | summarize value = sum(Quantity)'
    dimensions: []
    threshold: int(ingestionThresholdMb)
    window: 'P1D'
    frequency: 'PT1H'
    prodOnly: false
  }
  {
    name: 'runtime-setting-rejected'
    title: 'Runtime setting rejected'
    severity: 3
    scope: appInsightsId
    query: 'customMetrics | where name == "fakesurveygenerator.runtime_settings.rejected" | extend type = tostring(customDimensions["options.type"]) | summarize value = sum(valueSum) by type'
    dimensions: [ 'type' ]
    threshold: 0
    window: 'PT5M'
    frequency: 'PT5M'
    prodOnly: false
  }
]

resource logAlertRules 'Microsoft.Insights/scheduledQueryRules@2023-12-01' = [for alert in filter(logAlerts, a => prod || !a.prodOnly): {
  name: '${alert.name}-${environmentName}'
  location: location
  properties: {
    displayName: '${alert.title} (${environmentName})'
    description: 'Runbook: ${runbooks}#${alert.name}'
    severity: alert.severity
    enabled: true
    scopes: [ alert.scope ]
    evaluationFrequency: alert.frequency
    windowSize: alert.window
    skipQueryValidation: true
    criteria: {
      allOf: [
        {
          query: alert.query
          timeAggregation: 'Maximum'
          metricMeasureColumn: 'value'
          dimensions: [for dimension in alert.dimensions: { name: dimension, operator: 'Include', values: [ '*' ] }]
          operator: 'GreaterThan'
          threshold: alert.threshold
          failingPeriods: { numberOfEvaluationPeriods: 1, minFailingPeriodsToAlert: 1 }
        }
      ]
    }
    actions: { actionGroups: [ actionGroup.id ] }
  }
}]


resource deadLetters 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'dead-letters-${environmentName}'
  location: 'global'
  properties: {
    description: 'Dead letters. Runbook: ${runbooks}#dead-letters'
    severity: prod ? 2 : 3
    enabled: true
    autoMitigate: true
    scopes: [ serviceBus.id ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'dead-lettered'
          metricName: 'DeadletteredMessages'
          metricNamespace: 'Microsoft.ServiceBus/namespaces'
          dimensions: [ { name: 'EntityName', operator: 'Include', values: [ '*' ] } ]
          timeAggregation: 'Maximum'
          operator: 'GreaterThan'
          threshold: 0
        }
      ]
    }
    actions: [ { actionGroupId: actionGroup.id } ]
  }
}

var sqlPressure = [
  { name: 'sql-cpu', metric: 'cpu_percent', title: 'SQL CPU' }
  { name: 'sql-log-io', metric: 'log_write_percent', title: 'SQL log IO' }
]

resource sqlPressureAlerts 'Microsoft.Insights/metricAlerts@2018-03-01' = [for alert in (prod ? sqlPressure : []): {
  name: '${alert.name}-${environmentName}'
  location: 'global'
  properties: {
    description: '${alert.title} above 80% for 15 minutes. Runbook: ${runbooks}#sql-pressure'
    severity: 3
    enabled: true
    autoMitigate: true
    scopes: [ sqlServer::database.id ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: alert.metric
          metricName: alert.metric
          metricNamespace: 'Microsoft.Sql/servers/databases'
          timeAggregation: 'Average'
          operator: 'GreaterThan'
          threshold: 80
        }
      ]
    }
    actions: [ { actionGroupId: actionGroup.id } ]
  }
}]

output actionGroupId string = actionGroup.id
