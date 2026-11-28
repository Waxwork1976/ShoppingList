// ShoppingList ("Panier") — all Azure resources.
// Deploy with infra/setup.ps1 (first time) or infra/deploy.ps1 / the GitHub Actions workflow (updates).

targetScope = 'resourceGroup'

@description('Short lowercase prefix for resource names (letters and digits, 3-11 characters).')
@minLength(3)
@maxLength(11)
param namePrefix string = 'panier'

@description('Region for storage, Cosmos DB and the Function App.')
param location string = resourceGroup().location

@description('Region for the Azure AI Foundry resource (the nano model must be offered there).')
param aiLocation string = 'swedencentral'

@description('Client id of the Entra ID app registration used to sign in (created by setup.ps1).')
param authClientId string

@description('Comma separated emails that always have access, e.g. the household members.')
param allowedUsers string

@description('Comma separated Entra tenant ids allowed to sign in. Empty = personal and any work account (still limited to allowedUsers / the household).')
param allowedTenants string = ''

@description('Use the Cosmos DB free tier (only one free-tier account is allowed per subscription).')
param cosmosFreeTier bool = true

@description('Shared database throughput. 1000 RU/s is the free-tier allowance.')
@minValue(400)
param cosmosThroughput int = 1000

@description('Model deployed in Azure AI Foundry to read the promotions page.')
param aiModelName string = 'gpt-5-nano'
param aiModelVersion string = '2025-08-07'
@description('Deployment SKU, e.g. GlobalStandard or Standard (depends on the region).')
param aiDeploymentSku string = 'GlobalStandard'
@description('Capacity in thousands of tokens per minute.')
param aiCapacity int = 20

@description('When the promotions page is reread (NCRONTAB, UTC).')
param promoSchedule string = '0 0 6 * * *'

@description('Principal id (object id) of the person or pipeline running the deployment; gets data access to upload the website and images.')
param deployerPrincipalId string = ''
@allowed(['User', 'ServicePrincipal', 'Group'])
param deployerPrincipalType string = 'User'

param tags object = {
  app: 'shoppinglist'
}

var suffix = uniqueString(resourceGroup().id)
var storageName = toLower(take('${namePrefix}${suffix}', 24))
var cosmosName = toLower('${namePrefix}-db-${suffix}')
var functionName = toLower('${namePrefix}-api-${suffix}')
var planName = toLower('${namePrefix}-plan-${suffix}')
var aiName = toLower('${namePrefix}-ai-${suffix}')
var insightsName = '${namePrefix}-insights-${suffix}'
var workspaceName = '${namePrefix}-logs-${suffix}'
var deploymentContainer = 'deployments'
var imagesContainer = 'images'

// Built-in role definition ids
var roles = {
  storageBlobDataOwner: 'b7e6dc6d-f1e8-4753-8033-0f276bb0955b'
  storageBlobDataContributor: 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
  storageQueueDataContributor: '974c5e8b-45b9-4653-ba55-5f855dd0fb88'
  storageTableDataContributor: '0a9a7e1f-b9d0-4cc4-a60d-0319b160aaa3'
  cognitiveServicesOpenAIUser: '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
  monitoringMetricsPublisher: '3913510d-42f4-4e42-8a64-420c390055eb'
}

// ---------------------------------------------------------------------------
// Storage: static website ($web), product images, Functions runtime storage
// ---------------------------------------------------------------------------
resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageName
  location: location
  tags: tags
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    accessTier: 'Hot'
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: true // product images are public, read-only
    allowSharedKeyAccess: true // used only by the deploy scripts to enable the static website
    publicNetworkAccess: 'Enabled'
  }
}

var webOrigin = take(storage.properties.primaryEndpoints.web, length(storage.properties.primaryEndpoints.web) - 1)

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    cors: {
      corsRules: [
        {
          allowedOrigins: [webOrigin, 'http://localhost:3000']
          allowedMethods: ['PUT', 'GET', 'HEAD', 'OPTIONS']
          allowedHeaders: ['*']
          exposedHeaders: ['*']
          maxAgeInSeconds: 3600
        }
      ]
    }
    deleteRetentionPolicy: { enabled: true, days: 7 }
  }
}

resource images 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: imagesContainer
  properties: { publicAccess: 'Blob' }
}

resource deployments 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: deploymentContainer
  properties: { publicAccess: 'None' }
}

// ---------------------------------------------------------------------------
// Cosmos DB for NoSQL, free tier, Entra ID (RBAC) access only
// ---------------------------------------------------------------------------
resource cosmos 'Microsoft.DocumentDB/databaseAccounts@2024-05-15' = {
  name: cosmosName
  location: location
  tags: tags
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    enableFreeTier: cosmosFreeTier
    disableLocalAuth: true
    minimalTlsVersion: 'Tls12'
    consistencyPolicy: { defaultConsistencyLevel: 'Session' }
    locations: [
      { locationName: location, failoverPriority: 0, isZoneRedundant: false }
    ]
    backupPolicy: {
      type: 'Periodic'
      periodicModeProperties: {
        backupIntervalInMinutes: 1440
        backupRetentionIntervalInHours: 48
        backupStorageRedundancy: 'Local'
      }
    }
  }
}

resource database 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-05-15' = {
  parent: cosmos
  name: 'shoppinglist'
  properties: {
    resource: { id: 'shoppinglist' }
    options: { throughput: cosmosThroughput }
  }
}

var containers = [
  { name: 'catalog', pk: '/kind' }
  { name: 'lists', pk: '/listId' }
  { name: 'settings', pk: '/id' }
  { name: 'promos', pk: '/id' }
]

resource cosmosContainers 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-05-15' = [
  for c in containers: {
    parent: database
    name: c.name
    properties: {
      resource: {
        id: c.name
        partitionKey: { paths: [c.pk], kind: 'Hash' }
        indexingPolicy: {
          indexingMode: 'consistent'
          includedPaths: [{ path: '/*' }]
          excludedPaths: [{ path: '/"_etag"/?' }]
        }
      }
    }
  }
]

// ---------------------------------------------------------------------------
// Azure AI Foundry (AI Services) with a nano model for reading promotions
// ---------------------------------------------------------------------------
resource ai 'Microsoft.CognitiveServices/accounts@2024-10-01' = {
  name: aiName
  location: aiLocation
  tags: tags
  kind: 'AIServices'
  sku: { name: 'S0' }
  properties: {
    customSubDomainName: aiName
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
  }
}

resource aiDeployment 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: ai
  name: aiModelName
  sku: { name: aiDeploymentSku, capacity: aiCapacity }
  properties: {
    model: { format: 'OpenAI', name: aiModelName, version: aiModelVersion }
    versionUpgradeOption: 'OnceNewDefaultVersionAvailable'
  }
}

// ---------------------------------------------------------------------------
// Monitoring
// ---------------------------------------------------------------------------
resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: workspaceName
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: 1 }
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: insightsName
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
    DisableLocalAuth: true
  }
}

// ---------------------------------------------------------------------------
// Function App on the Flex Consumption plan (C#, .NET 8 isolated)
// ---------------------------------------------------------------------------
resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: planName
  location: location
  tags: tags
  kind: 'functionapp'
  sku: { name: 'FC1', tier: 'FlexConsumption' }
  properties: { reserved: true }
}

resource functionApp 'Microsoft.Web/sites@2024-04-01' = {
  name: functionName
  location: location
  tags: union(tags, { 'azd-service-name': 'api' })
  kind: 'functionapp,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: '${storage.properties.primaryEndpoints.blob}${deploymentContainer}'
          authentication: { type: 'SystemAssignedIdentity' }
        }
      }
      scaleAndConcurrency: {
        maximumInstanceCount: 40
        instanceMemoryMB: 2048
      }
      runtime: { name: 'dotnet-isolated', version: '8.0' }
    }
    siteConfig: {
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      cors: {
        allowedOrigins: [webOrigin, 'http://localhost:3000']
        supportCredentials: false
      }
      appSettings: [
        { name: 'AzureWebJobsStorage__accountName', value: storage.name }
        { name: 'AzureWebJobsStorage__credential', value: 'managedidentity' }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
        { name: 'APPLICATIONINSIGHTS_AUTHENTICATION_STRING', value: 'Authorization=AAD' }
        { name: 'COSMOS_ENDPOINT', value: cosmos.properties.documentEndpoint }
        { name: 'COSMOS_DATABASE', value: database.name }
        { name: 'STORAGE_BLOB_ENDPOINT', value: storage.properties.primaryEndpoints.blob }
        { name: 'IMAGES_CONTAINER', value: imagesContainer }
        { name: 'AUTH_CLIENT_ID', value: authClientId }
        { name: 'AUTH_AUTHORITY', value: '${environment().authentication.loginEndpoint}common/v2.0' }
        { name: 'AUTH_SCOPE', value: 'Lists.ReadWrite' }
        { name: 'AUTH_ALLOWED_TENANTS', value: allowedTenants }
        { name: 'ALLOWED_USERS', value: allowedUsers }
        { name: 'OPENAI_ENDPOINT', value: 'https://${ai.properties.customSubDomainName}.openai.azure.com/' }
        { name: 'OPENAI_DEPLOYMENT', value: aiDeployment.name }
        { name: 'PROMO_SCHEDULE', value: promoSchedule }
      ]
    }
  }
}

// ---------------------------------------------------------------------------
// Role assignments: the Function's identity reaches data without keys
// ---------------------------------------------------------------------------
resource fnStorageBlob 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, functionApp.id, roles.storageBlobDataOwner)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataOwner)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource fnStorageQueue 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, functionApp.id, roles.storageQueueDataContributor)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageQueueDataContributor)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource fnStorageTable 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, functionApp.id, roles.storageTableDataContributor)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageTableDataContributor)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource fnAi 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: ai
  name: guid(ai.id, functionApp.id, roles.cognitiveServicesOpenAIUser)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.cognitiveServicesOpenAIUser)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource fnInsights 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: insights
  name: guid(insights.id, functionApp.id, roles.monitoringMetricsPublisher)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.monitoringMetricsPublisher)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// Cosmos DB built-in "Data Contributor" (data plane RBAC)
resource fnCosmos 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: cosmos
  name: guid(cosmos.id, functionApp.id, 'data-contributor')
  properties: {
    roleDefinitionId: '${cosmos.id}/sqlRoleDefinitions/00000000-0000-0000-0000-000000000002'
    principalId: functionApp.identity.principalId
    scope: cosmos.id
  }
}

resource deployerBlob 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(deployerPrincipalId)) {
  scope: storage
  name: guid(storage.id, deployerPrincipalId, roles.storageBlobDataContributor)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataContributor)
    principalId: deployerPrincipalId
    principalType: deployerPrincipalType
  }
}

output storageAccountName string = storage.name
output webUrl string = webOrigin
output functionAppName string = functionApp.name
output apiBaseUrl string = 'https://${functionApp.properties.defaultHostName}/api'
output cosmosAccountName string = cosmos.name
output aiEndpoint string = 'https://${ai.properties.customSubDomainName}.openai.azure.com/'
