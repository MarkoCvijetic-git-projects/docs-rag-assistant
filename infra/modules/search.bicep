// Azure AI Search (ADR-0001): hybrid index with vectors and security filters.
// API keys are disabled; access is Entra ID with RBAC only.

param location string

@description('Globally unique name: https://<name>.search.windows.net.')
param name string

param tags object

@description('free for M1 (50 MB, 3 indexes, one per subscription, no semantic ranker); basic from M4.')
@allowed([
  'free'
  'basic'
  'standard'
])
param sku string

@description('Object ID of the developer who gets data-plane and index-management access. Empty skips the role assignments.')
param developerPrincipalId string

param developerPrincipalType string

// Built-in roles. Data roles read and write documents; Service Contributor creates and changes indexes.
var roles = {
  searchIndexDataContributor: '8ebe5a00-799e-43f5-93ac-243d3dce84a7'
  searchServiceContributor: '7ca78c08-252a-4471-8644-bb5ff32d4ba0'
}

resource search 'Microsoft.Search/searchServices@2025-05-01' = {
  name: name
  location: location
  tags: tags
  sku: {
    name: sku
  }
  // No managed identity yet: the service does not call other resources until integrated vectorization
  // or indexers are used, and the Free tier does not support one.
  properties: {
    replicaCount: 1
    partitionCount: 1
    // No admin or query keys: requests must carry an Entra token and pass RBAC.
    disableLocalAuth: true
    // The semantic ranker is not available on Free. On Basic and up, its free plan gives 1,000 queries a month.
    semanticSearch: sku == 'free' ? null : 'free'
    publicNetworkAccess: 'enabled'
  }
}

resource developerRoles 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for roleId in items(roles): if (!empty(developerPrincipalId)) {
    name: guid(search.id, developerPrincipalId, roleId.value)
    scope: search
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roleId.value)
      principalId: developerPrincipalId
      principalType: developerPrincipalType
    }
  }
]

@description('Endpoint for ConnectionStrings:search.')
output endpoint string = 'https://${search.name}.search.windows.net'
output name string = search.name
