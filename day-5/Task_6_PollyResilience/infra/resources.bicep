@description('The location used for all deployed resources')
param location string = resourceGroup().location

@description('Tags that will be applied to all resources')
param tags object = {}


param quotesApiExists bool

@description('Id of the user or app to assign application roles')
param principalId string

@description('Principal type of user or app')
param principalType string

@secure()
@description('Base64 key (32+ bytes) that signs the API\'s JWTs. Comes from the azd env (JWT_SIGNING_KEY), never from source.')
param jwtSigningKey string

@description('Entra ID directory (tenant) ID. Empty = Entra sign-in off. From azd env ENTRA_TENANT_ID.')
param entraTenantId string = ''

@description('Entra audience of this API (its client ID or api:// URI). From azd env ENTRA_AUDIENCE.')
param entraAudience string = ''

var abbrs = loadJsonContent('./abbreviations.json')
var resourceToken = uniqueString(subscription().id, resourceGroup().id, location)

// Monitor application with Azure Monitor
module monitoring 'br/public:avm/ptn/azd/monitoring:0.1.0' = {
  name: 'monitoring'
  params: {
    logAnalyticsName: '${abbrs.operationalInsightsWorkspaces}${resourceToken}'
    applicationInsightsName: '${abbrs.insightsComponents}${resourceToken}'
    applicationInsightsDashboardName: '${abbrs.portalDashboards}${resourceToken}'
    location: location
    tags: tags
  }
}
// Container registry
module containerRegistry 'br/public:avm/res/container-registry/registry:0.1.1' = {
  name: 'registry'
  params: {
    name: '${abbrs.containerRegistryRegistries}${resourceToken}'
    location: location
    tags: tags
    publicNetworkAccess: 'Enabled'
    roleAssignments:[
      {
        principalId: quotesApiIdentity.outputs.principalId
        principalType: 'ServicePrincipal'
        roleDefinitionIdOrName: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
      }
    ]
  }
}

// Container apps environment.
// Written directly (not the AVM module) to pin environmentMode. Azure's new default is 'Express', which
// rejects allowInsecure and ignores the registry identity, so the app could not pull from ACR.
// 'WorkloadProfiles' with the Consumption profile is the standard serverless environment.
resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' existing = {
  name: '${abbrs.operationalInsightsWorkspaces}${resourceToken}'
}

resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2026-07-01' = {
  name: '${abbrs.appManagedEnvironments}${resourceToken}'
  location: location
  tags: tags
  dependsOn: [monitoring]
  properties: {
    environmentMode: 'WorkloadProfiles'
    workloadProfiles: [
      {
        name: 'Consumption'
        workloadProfileType: 'Consumption'
      }
    ]
    zoneRedundant: false
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

module quotesApiIdentity 'br/public:avm/res/managed-identity/user-assigned-identity:0.2.1' = {
  name: 'quotesApiidentity'
  params: {
    name: '${abbrs.managedIdentityUserAssignedIdentities}quotesApi-${resourceToken}'
    location: location
  }
}
module quotesApiFetchLatestImage './modules/fetch-container-image.bicep' = {
  name: 'quotesApi-fetch-image'
  params: {
    exists: quotesApiExists
    name: 'quotes-api'
  }
}

module quotesApi 'br/public:avm/res/app/container-app:0.8.0' = {
  name: 'quotesApi'
  params: {
    name: 'quotes-api'
    ingressTargetPort: 8080
    // HTTPS only. Express environments reject allowInsecure, and the module's default is true.
    ingressAllowInsecure: false
    // SQLite lives in the container's /tmp, so each replica would have its own database.
    // One replica keeps reads and writes consistent; 0 lets it scale to zero when idle (no cost).
    scaleMinReplicas: 0
    scaleMaxReplicas: 1
    secrets: {
      secureList:  [
        {
          name: 'jwt-signing-key'
          value: jwtSigningKey
        }
      ]
    }
    containers: [
      {
        image: quotesApiFetchLatestImage.outputs.?containers[?0].?image ?? 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'
        name: 'main'
        resources: {
          cpu: json('0.5')
          memory: '1.0Gi'
        }
        env: [
          {
            name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
            value: monitoring.outputs.applicationInsightsConnectionString
          }
          {
            // The app reads AzureMonitor:ConnectionString (see ObservabilityExtensions); "__" maps to ":".
            name: 'AzureMonitor__ConnectionString'
            value: monitoring.outputs.applicationInsightsConnectionString
          }
          {
            name: 'Jwt__SigningKey'
            secretRef: 'jwt-signing-key'
          }
          {
            // Turns on the Entra JwtBearer scheme. Its metadata/signing-key downloads go through
            // the resilient "entra-metadata" HttpClient (Polly: retry, circuit breaker, timeouts).
            name: 'Entra__TenantId'
            value: entraTenantId
          }
          {
            name: 'Entra__Audience'
            value: entraAudience
          }
          {
            name: 'AZURE_CLIENT_ID'
            value: quotesApiIdentity.outputs.clientId
          }
          {
            name: 'PORT'
            value: '8080'
          }
        ]
      }
    ]
    managedIdentities:{
      systemAssigned: false
      userAssignedResourceIds: [quotesApiIdentity.outputs.resourceId]
    }
    registries:[
      {
        server: containerRegistry.outputs.loginServer
        identity: quotesApiIdentity.outputs.resourceId
      }
    ]
    environmentResourceId: containerAppsEnvironment.id
    workloadProfileName: 'Consumption'
    location: location
    tags: union(tags, { 'azd-service-name': 'quotes-api' })
  }
}
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = containerRegistry.outputs.loginServer
output AZURE_RESOURCE_QUOTES_API_ID string = quotesApi.outputs.resourceId
