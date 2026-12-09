using './main.bicep'

param environment = 'dev'
param location = 'South Africa North'
param applicationName = 'fake-survey-generator'
param dnsZoneName = 'mysecondarydomain.com'
param foundryLocation = 'francecentral'
param foundryDeveloperPrincipalIds = [
  '8faa7d79-19bf-4b73-a9b1-dbaf5efc3fcf'
]
