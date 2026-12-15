// Azure OpenAI (AI Foundry resource) with the chat and embedding deployments from ADR-0005.
// Keys are disabled: the only way in is Entra ID (DefaultAzureCredential locally, Managed Identity in Azure).

@description('Azure region. Must offer both models as Global Standard deployments.')
param location string

@description('Globally unique name. Also used as the custom subdomain: https://<name>.openai.azure.com/.')
param name string

param tags object

@description('Model deployments, created one after another (the service rejects parallel deployment changes).')
param deployments deploymentSpec[]

@description('Object ID of the developer (user) who gets data-plane access. Empty skips the role assignment.')
param developerPrincipalId string

@description('Type of developerPrincipalId: User for a person, ServicePrincipal for a CI identity.')
param developerPrincipalType string

type deploymentSpec = {
  @description('Neutral deployment name used by the code (chat, embedding). Never the model name.')
  name: string
  model: string
  version: string
  @description('Global Standard, so capacity is in thousands of tokens per minute (TPM).')
  capacityK: int
}

// Built-in role: call inference endpoints (chat, embeddings). Cannot see keys or change deployments.
var cognitiveServicesOpenAIUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'

resource account 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: name
  location: location
  tags: tags
  // AIServices is the current Foundry resource kind; it serves the Azure OpenAI API at <name>.openai.azure.com.
  kind: 'AIServices'
  sku: {
    name: 'S0'
  }
  properties: {
    // Required for Entra ID auth: tokens are issued for the custom subdomain, not the regional endpoint.
    customSubDomainName: name
    // No API keys. A leaked key would work from anywhere; an Entra token is short-lived and tied to an identity.
    disableLocalAuth: true
    // Dev resource reached from a laptop. Production (#36) adds private endpoints and turns this off.
    publicNetworkAccess: 'Enabled'
  }
}

@batchSize(1)
resource modelDeployments 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = [
  for d in deployments: {
    parent: account
    name: d.name
    sku: {
      name: 'GlobalStandard'
      capacity: d.capacityK
    }
    properties: {
      model: {
        format: 'OpenAI'
        name: d.model
        version: d.version
      }
      // Moves to a newer model version only when we change Bicep, so evals are comparable.
      versionUpgradeOption: 'NoAutoUpgrade'
    }
  }
]

// guid() makes the assignment name deterministic, so re-running the deployment does not create duplicates.
resource developerOpenAIUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(developerPrincipalId)) {
  name: guid(account.id, developerPrincipalId, cognitiveServicesOpenAIUser)
  scope: account
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesOpenAIUser)
    principalId: developerPrincipalId
    principalType: developerPrincipalType
  }
}

@description('Endpoint for ConnectionStrings:openai.')
output endpoint string = 'https://${account.properties.customSubDomainName}.openai.azure.com/'
output name string = account.name
