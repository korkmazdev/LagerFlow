// LagerFlow on Azure Container Apps - sized for a portfolio demo on student credit.
//
//   internet ──https──> web (nginx + Angular) ──> api ──> Azure SQL
//                                                  worker + RabbitMQ (sidecar) ──> fake ERP
//
// Deploy: see docs/DEPLOY.md. Everything here is idempotent, so running it again is safe.

@description('Short name used in every resource name.')
param name string = 'lagerflow'
param location string = resourceGroup().location

@description('Region for Azure SQL. Separate because regions run out of capacity independently: on a student subscription one region may take Container Apps but no new SQL servers.')
param sqlLocation string = location

@description('Image tag to run (the git SHA the pipeline built).')
param imageTag string = 'latest'
param imageRegistry string = 'ghcr.io/korkmazdev'

@description('owner/repo allowed to deploy through GitHub Actions (OIDC, no stored secret).')
param githubRepo string = 'korkmazdev/LagerFlow'

@secure()
param sqlAdminPassword string
@secure()
param jwtSigningKey string
@secure()
param mfaEncryptionKey string
@secure()
param adminPassword string
@secure()
param rabbitMqPassword string
@secure()
param erpApiKey string

// SQL Server names are global across Azure, so add something unique to this resource group
// (the region is part of it, so trying another region never collides with a failed attempt)
var suffix = uniqueString(resourceGroup().id, sqlLocation)
var sqlConnection = 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;Database=${name};User ID=lagerflow;Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False;Connection Timeout=60'

// ---------- database ----------
// Basic tier (~5 USD/month, always on). The serverless "free offer" sounds cheaper, but the
// worker polls the outbox every few seconds, so it would never pause and burn the free quota in days.
resource sql 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: '${name}-sql-${suffix}'
  location: sqlLocation
  properties: {
    administratorLogin: 'lagerflow'
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }

  // 0.0.0.0 = "allow Azure services". A private endpoint would be tighter, but needs a VNet
  // and costs more than the whole demo; the password is long and random and TLS is enforced.
  resource allowAzure 'firewallRules' = {
    name: 'AllowAzureServices'
    properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
  }

  resource db 'databases' = {
    name: name
    location: sqlLocation
    sku: { name: 'Basic', tier: 'Basic' }
  }
}

// ---------- container apps environment ----------
resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${name}-logs'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: json('0.2') } // hard stop so a log loop can't eat the credit
  }
}

resource env 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: '${name}-env'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

// ---------- apps ----------
resource web 'Microsoft.App/containerApps@2024-03-01' = {
  name: '${name}-web'
  location: location
  properties: {
    managedEnvironmentId: env.id
    configuration: {
      ingress: { external: true, targetPort: 8080, transport: 'auto', allowInsecure: false }
    }
    template: {
      containers: [
        {
          name: 'web'
          image: '${imageRegistry}/lagerflow-web:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            // inside the environment an app is reachable by its name; port 80 goes to its target port
            { name: 'API_UPSTREAM', value: 'http://${name}-api' }
          ]
        }
      ]
      // scale to zero when nobody is looking: the first visit takes a few seconds, the rest is free
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}

resource api 'Microsoft.App/containerApps@2024-03-01' = {
  name: '${name}-api'
  location: location
  properties: {
    managedEnvironmentId: env.id
    configuration: {
      ingress: { external: false, targetPort: 8080, transport: 'http' } // only web can reach it
      secrets: [
        { name: 'sql', value: sqlConnection }
        { name: 'jwt', value: jwtSigningKey }
        { name: 'mfa', value: mfaEncryptionKey }
        { name: 'admin-password', value: adminPassword }
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: '${imageRegistry}/lagerflow-api:${imageTag}'
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'ASPNETCORE_HTTP_PORTS', value: '8080' }
            { name: 'ConnectionStrings__Default', secretRef: 'sql' }
            { name: 'Jwt__SigningKey', secretRef: 'jwt' }
            { name: 'Mfa__EncryptionKey', secretRef: 'mfa' }
            { name: 'Seed__AdminEmail', value: 'admin@lagerflow.local' }
            { name: 'Seed__AdminPassword', secretRef: 'admin-password' }
            { name: 'Database__MigrateOnStartup', value: 'true' }
            // ingress -> nginx -> ingress -> api: two proxies, all on private addresses
            { name: 'ForwardedHeaders__ForwardLimit', value: '2' }
            { name: 'ForwardedHeaders__KnownNetworks__0', value: '10.0.0.0/8' }
            { name: 'ForwardedHeaders__KnownNetworks__1', value: '172.16.0.0/12' }
            { name: 'ForwardedHeaders__KnownNetworks__2', value: '100.64.0.0/10' }
          ]
          probes: [
            { type: 'Readiness', httpGet: { path: '/health', port: 8080 }, periodSeconds: 10 }
          ]
        }
      ]
      // kept at one: it runs the migrations, which the worker needs before it can start
      scale: { minReplicas: 1, maxReplicas: 1 }
    }
  }
}

resource erp 'Microsoft.App/containerApps@2024-03-01' = {
  name: '${name}-erp'
  location: location
  properties: {
    managedEnvironmentId: env.id
    configuration: {
      ingress: { external: false, targetPort: 8080, transport: 'http' }
      secrets: [ { name: 'erp-key', value: erpApiKey } ]
    }
    template: {
      containers: [
        {
          name: 'erp'
          image: '${imageRegistry}/lagerflow-fake-erp:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'ASPNETCORE_HTTP_PORTS', value: '8080' }
            { name: 'Erp__ApiKey', secretRef: 'erp-key' }
            { name: 'Erp__FailureRate', value: '0.2' }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}

// RabbitMQ runs as a sidecar of the worker: only the worker talks to it (the API writes to the
// outbox table, not to the broker), so it needs no ingress and no app of its own.
// Trade-off: no disk, so queued messages are lost if the replica restarts. The outbox still
// holds every event; for production this would be Azure Service Bus or RabbitMQ with storage.
resource worker 'Microsoft.App/containerApps@2024-03-01' = {
  name: '${name}-worker'
  location: location
  properties: {
    managedEnvironmentId: env.id
    configuration: {
      secrets: [
        { name: 'sql', value: sqlConnection }
        { name: 'erp-key', value: erpApiKey }
        { name: 'rabbit', value: rabbitMqPassword }
      ]
    }
    template: {
      containers: [
        {
          name: 'worker'
          image: '${imageRegistry}/lagerflow-worker:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'DOTNET_ENVIRONMENT', value: 'Production' }
            { name: 'ConnectionStrings__Default', secretRef: 'sql' }
            { name: 'Erp__BaseUrl', value: 'http://${name}-erp' }
            { name: 'Erp__ApiKey', secretRef: 'erp-key' }
            { name: 'RabbitMq__HostName', value: 'localhost' }
            { name: 'RabbitMq__UserName', value: 'lagerflow' }
            { name: 'RabbitMq__Password', secretRef: 'rabbit' }
          ]
        }
        {
          name: 'rabbitmq'
          image: 'rabbitmq:4-alpine'
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'RABBITMQ_DEFAULT_USER', value: 'lagerflow' }
            { name: 'RABBITMQ_DEFAULT_PASS', secretRef: 'rabbit' }
          ]
        }
      ]
      scale: { minReplicas: 1, maxReplicas: 1 } // a background worker has no requests to scale on
    }
  }
}

// ---------- deploy identity for GitHub Actions ----------
// A managed identity with a federated credential: GitHub proves "I am a workflow on
// korkmazdev/LagerFlow main" with a short-lived token, so there's no Azure password in GitHub.
resource deployer 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: '${name}-github-deployer'
  location: location

  resource github 'federatedIdentityCredentials' = {
    name: 'github-main'
    properties: {
      issuer: 'https://token.actions.githubusercontent.com'
      subject: 'repo:${githubRepo}:ref:refs/heads/main'
      audiences: [ 'api://AzureADTokenExchange' ]
    }
  }
}

// Contributor on this resource group only - it can update the apps, nothing else in the subscription
var contributorRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'b24988ac-6180-42a0-ab88-20f7382dd24c')
resource deployerRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, deployer.id, contributorRole)
  properties: {
    principalId: deployer.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: contributorRole
  }
}

output url string = 'https://${web.properties.configuration.ingress.fqdn}'
output deployerClientId string = deployer.properties.clientId
output tenantId string = tenant().tenantId
output subscriptionId string = subscription().subscriptionId
