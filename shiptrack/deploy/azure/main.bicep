// ShipTrack on Azure — cost-conscious defaults (serverless SQL, serverless Cosmos DB, scale-to-zero Container Apps).
//
//   az group create -n rg-shiptrack-dev -l eastus2
//   az deployment group create -g rg-shiptrack-dev -f main.bicep -p main.dev.bicepparam \
//      -p sqlAdminPassword=... jwtSigningKey=... imageTag=<sha>
//
// Local equivalents: SQL Server container → Azure SQL, MongoDB → Cosmos DB (Mongo API),
// Redis → Azure Cache for Redis, RabbitMQ → Azure Service Bus, Aspire dashboard → Application Insights.

targetScope = 'resourceGroup'

@description('Short environment name used in resource names.')
@allowed(['dev', 'prod'])
param environmentName string = 'dev'
param location string = resourceGroup().location

@description('Registry prefix that holds shiptrack-* images, e.g. ghcr.io/<owner> or <acr>.azurecr.io.')
param containerRegistry string
param imageTag string = 'latest'

param sqlAdminLogin string = 'shiptrackadmin'
@secure()
param sqlAdminPassword string
@secure()
@minLength(32)
param jwtSigningKey string

@description('Optional GitHub OAuth app credentials.')
param githubClientId string = ''
@secure()
param githubClientSecret string = ''

@description('SMTP relay for notification emails (e.g. Azure Communication Services or SendGrid).')
param smtpHost string = ''
param smtpPort int = 587

param minReplicas int = 0

var prefix = 'shiptrack-${environmentName}'
var suffix = uniqueString(resourceGroup().id)
var tags = { app: 'shiptrack', env: environmentName }

// ---------- Observability ----------
resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${prefix}-logs'
  location: location
  tags: tags
  properties: { sku: { name: 'PerGB2018' }, retentionInDays: 30 }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: '${prefix}-ai'
  location: location
  tags: tags
  kind: 'web'
  properties: { Application_Type: 'web', WorkspaceResourceId: logs.id }
}

// ---------- Data ----------
resource sql 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: 'sql-${prefix}-${suffix}'
  location: location
  tags: tags
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

// Allows traffic from Azure services (Container Apps). For production, prefer VNet integration + private endpoints.
resource sqlAllowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sql
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

// Serverless tier auto-pauses after an hour idle, so a demo costs close to nothing when unused.
resource sqlDbs 'Microsoft.Sql/servers/databases@2023-08-01-preview' = [for db in ['ShipTrackIdentity', 'ShipTrackOrders']: {
  parent: sql
  name: db
  location: location
  tags: tags
  sku: { name: 'GP_S_Gen5_1', tier: 'GeneralPurpose' }
  properties: { autoPauseDelay: 60, minCapacity: json('0.5'), zoneRedundant: false }
}]

resource cosmos 'Microsoft.DocumentDB/databaseAccounts@2024-05-15' = {
  name: 'cosmos-${prefix}-${suffix}'
  location: location
  tags: tags
  kind: 'MongoDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    apiProperties: { serverVersion: '7.0' }
    capabilities: [{ name: 'EnableServerless' }, { name: 'EnableMongo' }]
    locations: [{ locationName: location, failoverPriority: 0 }]
    consistencyPolicy: { defaultConsistencyLevel: 'Session' }
  }
}

resource cosmosDb 'Microsoft.DocumentDB/databaseAccounts/mongodbDatabases@2024-05-15' = {
  parent: cosmos
  name: 'shiptrack-tracking'
  properties: { resource: { id: 'shiptrack-tracking' } }
}

resource redis 'Microsoft.Cache/redis@2024-03-01' = {
  name: 'redis-${prefix}-${suffix}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'Basic', family: 'C', capacity: 0 }
    enableNonSslPort: false
    minimumTlsVersion: '1.2'
  }
}

// ---------- Messaging ----------
// Standard tier is required for topics, which MassTransit uses for publish/subscribe.
resource serviceBus 'Microsoft.ServiceBus/namespaces@2022-10-01-preview' = {
  name: 'sb-${prefix}-${suffix}'
  location: location
  tags: tags
  sku: { name: 'Standard', tier: 'Standard' }
}

resource serviceBusRule 'Microsoft.ServiceBus/namespaces/AuthorizationRules@2022-10-01-preview' existing = {
  parent: serviceBus
  name: 'RootManageSharedAccessKey'
}

// ---------- Compute ----------
resource containerEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: '${prefix}-env'
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: { customerId: logs.properties.customerId, sharedKey: logs.listKeys().primarySharedKey }
    }
  }
}

var sqlConn = 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False'
var commonEnv = {
  ASPNETCORE_ENVIRONMENT: environmentName == 'prod' ? 'Production' : 'Staging'
  Messaging__Transport: 'AzureServiceBus'
  APPLICATIONINSIGHTS_CONNECTION_STRING: appInsights.properties.ConnectionString
}
var commonSecrets = {
  Jwt__SigningKey: { secretName: 'jwt-signing-key', value: jwtSigningKey }
  ConnectionStrings__ServiceBus: { secretName: 'servicebus', value: serviceBusRule.listKeys().primaryConnectionString }
}
var image = '${containerRegistry}/shiptrack'

module identity 'modules/container-app.bicep' = {
  name: 'identity'
  params: {
    name: 'identity'
    location: location
    environmentId: containerEnv.id
    image: '${image}-identity:${imageTag}'
    minReplicas: minReplicas
    env: union(commonEnv, {
      OTEL_SERVICE_NAME: 'identity'
      GitHub__ClientId: githubClientId
      Frontend__AllowedRedirectOrigins__0: 'https://web-react.${containerEnv.properties.defaultDomain}'
      Frontend__AllowedRedirectOrigins__1: 'https://web-angular.${containerEnv.properties.defaultDomain}'
    })
    secretEnv: union(commonSecrets, {
      ConnectionStrings__IdentityDb: { secretName: 'identity-db', value: '${sqlConn};Database=ShipTrackIdentity' }
      GitHub__ClientSecret: { secretName: 'github-secret', value: empty(githubClientSecret) ? 'unset' : githubClientSecret }
    })
  }
  dependsOn: [sqlDbs]
}

module orders 'modules/container-app.bicep' = {
  name: 'orders'
  params: {
    name: 'orders'
    location: location
    environmentId: containerEnv.id
    image: '${image}-orders:${imageTag}'
    minReplicas: minReplicas
    maxReplicas: 5
    env: union(commonEnv, { OTEL_SERVICE_NAME: 'orders' })
    secretEnv: union(commonSecrets, {
      ConnectionStrings__OrdersDb: { secretName: 'orders-db', value: '${sqlConn};Database=ShipTrackOrders' }
      ConnectionStrings__Redis: { secretName: 'redis', value: '${redis.properties.hostName}:6380,password=${redis.listKeys().primaryKey},ssl=True,abortConnect=False' }
    })
  }
  dependsOn: [sqlDbs]
}

module tracking 'modules/container-app.bicep' = {
  name: 'tracking'
  params: {
    name: 'tracking'
    location: location
    environmentId: containerEnv.id
    image: '${image}-tracking:${imageTag}'
    // SignalR keeps connections open; one warm replica avoids cold starts for the live map.
    minReplicas: max(minReplicas, 1)
    stickySessions: true
    env: union(commonEnv, { OTEL_SERVICE_NAME: 'tracking' })
    secretEnv: union(commonSecrets, {
      ConnectionStrings__TrackingDb: { secretName: 'tracking-db', value: replace(cosmos.listConnectionStrings().connectionStrings[0].connectionString, '/?', '/shiptrack-tracking?') }
    })
  }
  dependsOn: [cosmosDb]
}

module notifications 'modules/container-app.bicep' = {
  name: 'notifications'
  params: {
    name: 'notifications'
    location: location
    environmentId: containerEnv.id
    image: '${image}-notifications:${imageTag}'
    minReplicas: 1 // must stay up to consume messages
    maxReplicas: 2
    env: union(commonEnv, {
      OTEL_SERVICE_NAME: 'notifications'
      Smtp__Host: empty(smtpHost) ? 'localhost' : smtpHost
      Smtp__Port: smtpPort
      Smtp__EnableSsl: true
      Notifications__TrackingBaseUrl: 'https://web-react.${containerEnv.properties.defaultDomain}'
    })
    secretEnv: commonSecrets
  }
}

module gateway 'modules/container-app.bicep' = {
  name: 'gateway'
  params: {
    name: 'gateway'
    location: location
    environmentId: containerEnv.id
    image: '${image}-gateway:${imageTag}'
    external: true
    minReplicas: minReplicas
    env: {
      ASPNETCORE_ENVIRONMENT: commonEnv.ASPNETCORE_ENVIRONMENT
      OTEL_SERVICE_NAME: 'gateway'
      APPLICATIONINSIGHTS_CONNECTION_STRING: appInsights.properties.ConnectionString
      // Internal apps are reachable as http://<app-name> inside the environment.
      ReverseProxy__Clusters__identity__Destinations__d1__Address: 'http://identity'
      ReverseProxy__Clusters__orders__Destinations__d1__Address: 'http://orders'
      ReverseProxy__Clusters__tracking__Destinations__d1__Address: 'http://tracking'
      HealthTargets__identity: 'http://identity'
      HealthTargets__orders: 'http://orders'
      HealthTargets__tracking: 'http://tracking'
      HealthTargets__notifications: 'http://notifications'
      Cors__AllowedOrigins__0: 'https://web-react.${containerEnv.properties.defaultDomain}'
      Cors__AllowedOrigins__1: 'https://web-angular.${containerEnv.properties.defaultDomain}'
    }
  }
}

module webApps 'modules/container-app.bicep' = [for app in ['react', 'angular']: {
  name: 'web-${app}'
  params: {
    name: 'web-${app}'
    location: location
    environmentId: containerEnv.id
    image: '${image}-web-${app}:${imageTag}'
    external: true
    targetPort: 80
    healthPath: ''
    minReplicas: minReplicas
    env: { GATEWAY_UPSTREAM: gateway.outputs.url }
  }
}]

output gatewayUrl string = gateway.outputs.url
output reactUrl string = webApps[0].outputs.url
output angularUrl string = webApps[1].outputs.url
output appInsightsName string = appInsights.name
