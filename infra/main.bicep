// Dev environment for M1 (#7): Azure OpenAI and Azure AI Search, Entra ID only, in one resource group.
// Full infrastructure (Storage, Service Bus, Cosmos DB, Functions, API hosting, monitoring) comes in M7 (#36).
//
// Subscription scope, so the template also creates the resource group: the whole dev environment
// is torn down with a single `az group delete` (NFR-5).
targetScope = 'subscription'

@description('Short environment name used in resource names and tags.')
@maxLength(8)
param environmentName string = 'dev'

@description('Region for all resources. Must offer gpt-5.4-mini, text-embedding-3-large (ADR-0005) and gpt-5.5 (ADR-0008) as Global Standard.')
param location string = 'swedencentral'

@description('AI Search tier (ADR-0001): free for M1, basic once the semantic ranker and a larger corpus are needed (M4).')
@allowed([
  'free'
  'basic'
])
param searchSku string = 'free'

@description('Object ID of the developer identity that gets data-plane access (az ad signed-in-user show --query id -o tsv). Empty skips role assignments.')
param developerPrincipalId string = ''

@allowed([
  'User'
  'ServicePrincipal'
])
param developerPrincipalType string = 'User'

@description('Chat deployment capacity, in thousands of tokens per minute.')
@minValue(1)
param chatCapacityK int = 50

@description('Embedding deployment capacity, in thousands of tokens per minute. Re-indexing is the peak load.')
@minValue(1)
param embeddingCapacityK int = 100

@description('LLM judge deployment capacity, in thousands of tokens per minute. Only the eval runner uses it (ADR-0008).')
@minValue(1)
param judgeCapacityK int = 50

var project = 'docsrag'
var tags = {
  project: 'docs-rag-assistant'
  environment: environmentName
  managedBy: 'bicep'
}

// The resource group name is readable; resource names get a short hash of subscription + environment,
// because OpenAI subdomains and Search names must be unique across all of Azure.
var suffix = substring(uniqueString(subscription().id, project, environmentName), 0, 6)

resource rg 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${project}-${environmentName}'
  location: location
  tags: tags
}

module openai 'modules/openai.bicep' = {
  scope: rg
  params: {
    name: 'oai-${project}-${environmentName}-${suffix}'
    location: location
    tags: tags
    // Deployment names are neutral; model names and versions live only here (ADR-0005).
    deployments: [
      {
        name: 'chat'
        model: 'gpt-5.4-mini'
        version: '2026-03-17'
        capacityK: chatCapacityK
      }
      {
        name: 'embedding'
        model: 'text-embedding-3-large'
        version: '1'
        capacityK: embeddingCapacityK
      }
      {
        name: 'judge'
        model: 'gpt-5.5'
        version: '2026-04-24'
        capacityK: judgeCapacityK
      }
    ]
    developerPrincipalId: developerPrincipalId
    developerPrincipalType: developerPrincipalType
  }
}

module search 'modules/search.bicep' = {
  scope: rg
  params: {
    name: 'srch-${project}-${environmentName}-${suffix}'
    location: location
    tags: tags
    sku: searchSku
    developerPrincipalId: developerPrincipalId
    developerPrincipalType: developerPrincipalType
  }
}

output resourceGroupName string = rg.name
@description('Value for: dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:openai <value>')
output openaiEndpoint string = openai.outputs.endpoint
@description('Value for: dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:search <value>')
output searchEndpoint string = search.outputs.endpoint
