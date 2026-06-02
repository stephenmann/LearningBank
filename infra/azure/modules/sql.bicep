@description('Azure SQL logical server name (must be globally unique).')
param name string

@description('Location for the SQL server and database.')
param location string

@description('Database name.')
param databaseName string

@description('Entra ID (Azure AD) administrator login display name for the SQL server.')
param aadAdminLogin string

@description('Entra ID (Azure AD) administrator object ID (SID) for the SQL server.')
param aadAdminObjectId string

@description('Entra ID administrator principal type: User, Group, or Application.')
@allowed([
  'User'
  'Group'
  'Application'
])
param aadAdminPrincipalType string = 'Application'

@description('Maximum vCores for the serverless database (auto-scales down to minCapacity).')
param maxVCores int = 1

@description('Minimum vCores the serverless database scales down to.')
param minCapacity string = '0.5'

@description('Idle minutes before the serverless database auto-pauses. -1 disables auto-pause.')
param autoPauseDelay int = 60

@description('Optional user-assigned managed identity resource ID to attach as the SQL logical server identity.')
param userAssignedIdentityResourceId string = ''

@description('Set true to enable zone redundancy for the database.')
param enableZoneRedundancy bool = false

@description('SQL server public network access mode.')
@allowed([
  'Enabled'
  'Disabled'
])
param publicNetworkAccess string = 'Enabled'

@description('Set true to configure SQL auditing to Azure Monitor logs.')
param enableAuditing bool = true

@description('Set true to configure SQL vulnerability assessment recurring scans.')
param enableVulnerabilityAssessment bool = true

@description('Storage container path used by SQL vulnerability assessment scans (for example: https://mystorage.blob.core.windows.net/sqlva).')
param vulnerabilityAssessmentStorageContainerPath string = ''

@description('Set true to create a private endpoint for the SQL server.')
param enablePrivateEndpoint bool = false

@description('Subnet resource ID used by the SQL private endpoint when enabled.')
param privateEndpointSubnetResourceId string = ''

@description('Private DNS zone resource ID for privatelink.database.windows.net used by the SQL private endpoint.')
param privateDnsZoneResourceId string = ''

var createSqlPrivateEndpoint = enablePrivateEndpoint && !empty(privateEndpointSubnetResourceId)
var linkSqlPrivateDnsZone = createSqlPrivateEndpoint && !empty(privateDnsZoneResourceId)
var configureSqlVulnerabilityAssessment = enableVulnerabilityAssessment && !empty(vulnerabilityAssessmentStorageContainerPath)

// Entra-only authentication: no SQL logins/passwords exist on this server.
resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: name
  location: location
  identity: !empty(userAssignedIdentityResourceId) ? {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${userAssignedIdentityResourceId}': {}
    }
  } : null
  properties: {
    minimalTlsVersion: '1.2'
    primaryUserAssignedIdentityId: !empty(userAssignedIdentityResourceId) ? userAssignedIdentityResourceId : null
    publicNetworkAccess: publicNetworkAccess
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: aadAdminPrincipalType
      login: aadAdminLogin
      sid: aadAdminObjectId
      tenantId: subscription().tenantId
      azureADOnlyAuthentication: true
    }
  }
}

// General Purpose serverless tier (cost-minimized: auto-pauses when idle).
resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: location
  sku: {
    name: 'GP_S_Gen5'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: maxVCores
  }
  properties: {
    autoPauseDelay: autoPauseDelay
    minCapacity: json(minCapacity)
    zoneRedundant: enableZoneRedundancy
  }
}

// Allow Azure-internal services (App Service managed identities) to reach the server.
resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = if (publicNetworkAccess == 'Enabled') {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource sqlAuditingSettings 'Microsoft.Sql/servers/auditingSettings@2023-08-01-preview' = if (enableAuditing) {
  name: 'default'
  parent: sqlServer
  properties: {
    state: 'Enabled'
    isAzureMonitorTargetEnabled: true
    auditActionsAndGroups: [
      'BATCH_COMPLETED_GROUP'
      'SUCCESSFUL_DATABASE_AUTHENTICATION_GROUP'
      'FAILED_DATABASE_AUTHENTICATION_GROUP'
    ]
  }
}

resource sqlVulnerabilityAssessment 'Microsoft.Sql/servers/vulnerabilityAssessments@2023-08-01-preview' = if (configureSqlVulnerabilityAssessment) {
  name: 'default'
  parent: sqlServer
  properties: {
    storageContainerPath: vulnerabilityAssessmentStorageContainerPath
    recurringScans: {
      isEnabled: true
      emailSubscriptionAdmins: true
      emails: []
    }
  }
}

resource sqlPrivateEndpoint 'Microsoft.Network/privateEndpoints@2023-09-01' = if (createSqlPrivateEndpoint) {
  name: '${name}-pe'
  location: location
  properties: {
    subnet: {
      id: privateEndpointSubnetResourceId
    }
    privateLinkServiceConnections: [
      {
        name: '${name}-pe-connection'
        properties: {
          privateLinkServiceId: sqlServer.id
          groupIds: [
            'sqlServer'
          ]
        }
      }
    ]
  }
}

resource sqlPrivateDnsZone 'Microsoft.Network/privateDnsZones@2020-06-01' existing = if (linkSqlPrivateDnsZone) {
  scope: resourceGroup(split(privateDnsZoneResourceId, '/')[2], split(privateDnsZoneResourceId, '/')[4])
  name: split(privateDnsZoneResourceId, '/')[8]
}

resource sqlPrivateDnsZoneGroup 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2023-09-01' = if (linkSqlPrivateDnsZone) {
  name: '${name}-zonegroup'
  parent: sqlPrivateEndpoint
  properties: {
    privateDnsZoneConfigs: [
      {
        name: 'sql-private-dns'
        properties: {
          privateDnsZoneId: sqlPrivateDnsZone.id
        }
      }
    ]
  }
}

output serverFqdn string = sqlServer.properties.fullyQualifiedDomainName
output databaseName string = sqlDatabase.name
output serverName string = sqlServer.name
