# infra

Bicep templates for the Azure resources in [SPEC §6](../docs/SPEC.md#6-azure-resources).
This folder holds the **dev environment for M1** (#7): Azure OpenAI and Azure AI Search. The full infrastructure (Storage, Service Bus, Cosmos DB, Functions, API hosting, monitoring, budget alert) comes in M7 (#36).

| File | What it is |
|---|---|
| `main.bicep` | Entry point, subscription scope. Creates `rg-docsrag-<env>` and calls the modules |
| `main.dev.bicepparam` | Dev parameters: region, Search tier, model capacity. No secrets or IDs |
| `modules/openai.bicep` | Foundry (`AIServices`) account with the `chat` and `embedding` deployments from [ADR-0005](../docs/adr/0005-chat-and-embedding-models.md) and the eval-only `judge` deployment from [ADR-0008](../docs/adr/0008-llm-judge-model.md), keys disabled |
| `modules/search.bicep` | AI Search service ([ADR-0001](../docs/adr/0001-azure-ai-search-as-retrieval-store.md)), keys disabled |
| `bicepconfig.json` | Linter rules; CI fails on any rule set to `error` |

## What gets created

| Resource | Name | Dev tier |
|---|---|---|
| Resource group | `rg-docsrag-dev` | |
| Azure OpenAI (Foundry) | `oai-docsrag-dev-<hash>` | S0; deployments `chat` (`gpt-5.4-mini`, 50K TPM), `embedding` (`text-embedding-3-large`, 100K TPM) and `judge` (`gpt-5.5`, 50K TPM, evals only), Global Standard |
| Azure AI Search | `srch-docsrag-dev-<hash>` | Free (switch to `basic` in M4 for the semantic ranker) |

`<hash>` is 6 characters derived from the subscription and environment, because both names must be globally unique. Running the same deployment again finds the same names and changes nothing (idempotent).

Both services have **`disableLocalAuth: true`**: there are no API keys to leak. The developer identity gets these roles (least privilege, scoped to the single resource):

| Role | Scope | Why |
|---|---|---|
| Cognitive Services OpenAI User | OpenAI account | Call chat and embeddings; cannot read keys or change deployments |
| Search Index Data Contributor | Search service | Read and write documents in indexes |
| Search Service Contributor | Search service | Create and update indexes (the API creates `chunks-v1` on startup) |

## Deploy

Not deployed from CI. Run it yourself with the Azure CLI, in the subscription you mean to use:

```bash
az login
az account set --subscription "<subscription name or id>"
az account show --query "{name:name, user:user.name}" -o table   # check before deploying

# Preview: what would be created or changed, nothing is applied
az deployment sub what-if \
  --location swedencentral \
  --template-file infra/main.bicep \
  --parameters infra/main.dev.bicepparam \
  --parameters developerPrincipalId=$(az ad signed-in-user show --query id -o tsv)

# Apply
az deployment sub create \
  --name docsrag-dev \
  --location swedencentral \
  --template-file infra/main.bicep \
  --parameters infra/main.dev.bicepparam \
  --parameters developerPrincipalId=$(az ad signed-in-user show --query id -o tsv)
```

Then put the endpoints in user secrets (they are deployment outputs):

```bash
az deployment sub show --name docsrag-dev --query properties.outputs -o json
dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:openai "<openaiEndpoint>"
dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:search "<searchEndpoint>"
```

Role assignments can take a few minutes to apply. Until then, requests return 401/403.

## Before the first deploy

- **Region and quota.** Check that the region offers all three models as Global Standard and that the subscription has quota:
  `az cognitiveservices model list --location swedencentral --query "[?model.name=='gpt-5.4-mini' || model.name=='text-embedding-3-large' || model.name=='gpt-5.5'].{model:model.name, version:model.version, skus:model.skus[].name}" -o table`
  and `az cognitiveservices usage list --location swedencentral -o table`. If quota is lower, lower `chatCapacityK`, `embeddingCapacityK` or `judgeCapacityK`.
- **One Free Search service per subscription.** If one already exists, use `searchSku=basic` or reuse it.

## Cost and teardown

Search Free and the OpenAI account cost nothing while idle; OpenAI is billed per token. Basic Search is about $75/month while it exists. Delete everything with:

```bash
az group delete --name rg-docsrag-dev --yes
```

The Foundry account is soft-deleted for 48 hours, so redeploying with the same name in that window fails until it is purged:
`az cognitiveservices account purge --location swedencentral --resource-group rg-docsrag-dev --name <name>`.
