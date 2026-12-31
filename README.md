# docs-rag-assistant

[![CI](https://github.com/MarkoCvijetic-git-projects/docs-rag-assistant/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/MarkoCvijetic-git-projects/docs-rag-assistant/actions/workflows/ci.yml)

An AI assistant that answers questions from internal documentation **with source citations**, built on .NET 10 and Azure.

> **Q:** How many days of annual leave do I get after 5 years?
> **A:** 23 days. — *Source: Employee Handbook, Article 14*
>
> If the answer is not in the documents: *"I don't have that information in the documentation."* No hallucinated answers.

> 🚧 **Status: work in progress.** See the [plan](docs/PLAN.md) and the [issues](../../issues).

## Goals

- Retrieval-augmented generation (RAG) that answers from the documents, with citations
- **Document-level access control** with Microsoft Entra ID groups (HR documents are visible only to HR)
- **Evals with numbers**: retrieval recall@k / MRR, groundedness and correctness, compared before and after each change
- Production on Azure: Managed Identity everywhere, IaC with Bicep, OpenTelemetry, cost tracking per request

## Planned stack

| Area | Choice |
|---|---|
| API | .NET 10, ASP.NET Core Web API, SSE streaming |
| LLM abstraction | `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) |
| Corpus | Microsoft Cloud Adoption Framework docs, 190 articles at a pinned commit ([ADR-0006](docs/adr/0006-seed-corpus-cloud-adoption-framework.md)) |
| Models | Azure OpenAI: `gpt-5.4-mini` chat, `text-embedding-3-large` @ 1024 dims ([ADR-0005](docs/adr/0005-chat-and-embedding-models.md)) |
| Retrieval | Azure AI Search: hybrid (BM25 + vector) + semantic ranker ([ADR-0001](docs/adr/0001-azure-ai-search-as-retrieval-store.md)) |
| Ingestion | Azure Blob Storage → Azure Functions → Service Bus |
| Auth | Entra ID, group-based security trimming ([ADR-0002](docs/adr/0002-entra-group-security-trimming.md)) |
| Metadata & chat history | Azure Cosmos DB for NoSQL, serverless ([ADR-0004](docs/adr/0004-cosmos-db-for-metadata-conversations-feedback.md)) |
| Frontend | Minimal React SPA + MSAL ([ADR-0003](docs/adr/0003-minimal-react-frontend.md)) |
| Local dev | .NET Aspire |
| Infra / CI | Bicep, GitHub Actions (OIDC) |
| Observability | OpenTelemetry, Application Insights |

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (version pinned in [`global.json`](global.json))
- A container runtime: [Docker Desktop](https://www.docker.com/products/docker-desktop/) or [Podman](https://podman.io/) (for Podman, set `ASPIRE_CONTAINER_RUNTIME=podman`)
- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli), signed in with `az login`, for Azure OpenAI and AI Search
- Optional: Visual Studio 2026, Rider or VS Code with C# Dev Kit

### Local environment

`dotnet run --project src/DocsRag.AppHost` starts everything with one command:

| Resource | Locally | In Azure |
|---|---|---|
| `api` | .NET project | API hosting (#36) |
| `ingestion` | Azure Functions project | Function App |
| Blob container `documents` | Azurite (container) | Storage account |
| Queue `ingestion` | Service Bus emulator (container, with its own SQL Server) | Service Bus |
| Database `docsrag` (`documents`, `conversations`) | Cosmos DB emulator (container) | Cosmos DB serverless |
| `openai`, `search` | **Real Azure resources** (no emulator exists) | Same |

There are no keys anywhere. Azure OpenAI and AI Search are reached with `DefaultAzureCredential`, which locally uses your `az login` account. Set their endpoints once, in user secrets outside the repo:

```bash
dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:openai "https://<name>.openai.azure.com/"
dotnet user-secrets --project src/DocsRag.AppHost set ConnectionStrings:search "https://<name>.search.windows.net"
```

The dev Azure resources and the role assignments for your account are defined in Bicep: see [infra/README.md](infra/README.md) for the deploy, what-if and teardown commands.

### Build, test, run

```bash
dotnet build DocsRag.slnx
dotnet test --solution DocsRag.slnx        # no Docker or Azure needed
dotnet run --project src/DocsRag.AppHost   # needs Docker running

# Same test run as CI, with coverage (Cobertura) and TRX results in TestResults/
dotnet test --solution DocsRag.slnx --coverage --coverage-output-format cobertura --report-trx --results-directory TestResults
```

CI (`.github/workflows/ci.yml`) runs on every pull request and push to `main`: format check, build with warnings as errors, all tests, and a coverage summary on the run page. `main` is protected: changes go through a pull request and the CI check must pass. Dependabot (`.github/dependabot.yml`) opens weekly update PRs for NuGet packages and GitHub Actions.

The AppHost prints the dashboard URL (with a login token). There you can see every resource with its logs, traces, metrics and health. The first run pulls the emulator images and takes a few minutes.

### Upload a document

```bash
# Against the API started by the AppHost. Development only until authentication (#27).
curl -F "file=@handbook.md" -F "allowedGroups=everyone" <api-url>/api/documents
curl -F "file=@handbook.md" -F "documentId=<id>" <api-url>/api/documents   # a new version
curl <api-url>/api/documents
curl -X DELETE <api-url>/api/documents/<id>
curl -X POST <api-url>/api/admin/reindex                              # after a change of parsing or chunking
```

The original goes to Blob Storage and the metadata to Cosmos DB, with status `Pending`. The `ingestion` Function then parses, chunks, embeds and indexes it, and the status becomes `Indexed` or `Failed` (with the reason in `error`). Markdown, Word and PDF files are supported, except scanned PDFs, which contain no text. The search index has to exist: "Index the corpus" below creates it.

### Index the corpus

```bash
# Parse, chunk and count embedding tokens. No Azure calls.
dotnet run scripts/ingest-local.cs -- corpus/caf --dry-run

# Index into Azure AI Search. Needs the dev resources (infra/README.md) and `az login`.
export DOCSRAG_OPENAI_ENDPOINT="<openaiEndpoint>"
export DOCSRAG_SEARCH_ENDPOINT="<searchEndpoint>"
dotnet run scripts/ingest-local.cs -- corpus/caf
```

The script creates or updates the `chunks-v1` index from the schema in code, and then runs every file through the same `DocumentIngestor` the ingestion Function will use. Document IDs are derived from file paths and chunk keys are deterministic, so running it again overwrites the same entries instead of adding duplicates.

### End-to-end smoke test

```bash
# Needs the dev resources (infra/README.md) and `az login`. Without the variables the tests are skipped.
export DOCSRAG_OPENAI_ENDPOINT="<openaiEndpoint>"
export DOCSRAG_SEARCH_ENDPOINT="<searchEndpoint>"
dotnet test --project tests/DocsRag.SmokeTests
```

The smoke tests (category `Smoke`) create a temporary index named `smoke-<timestamp>-<random>`, ingest three small fictional documents from `tests/DocsRag.SmokeTests/Documents/`, ask real questions through `AskQuestionHandler` with the real chat model, and delete the index at the end. The documents describe a made-up company, so a correct answer can only come from them and not from what the model already knows. They check that an answer cites the right document and that a question the documents do not answer gets the refusal. In CI the variables are not set, so the tests show as skipped.

### Retrieval eval

```bash
# Same variables and `az login` as above, with the corpus indexed into chunks-v1.
dotnet run --project src/DocsRag.Evals -- retrieval
```

Runs the golden questions (`evals/datasets/msdocs-qa-v1.jsonl`) through the retriever and writes Recall@1/3/5/10, MRR and nDCG@10, at document and at section level, to `artifacts/evals/` as JSON and Markdown. See [evals/README.md](evals/README.md).

### Solution layout

| Project | Role |
|---|---|
| `src/DocsRag.Domain` | Entities and value objects, no dependencies |
| `src/DocsRag.Application` | Use cases and ports (`IRetriever`, `IChunker`, ...) |
| `src/DocsRag.Infrastructure` | Adapters: AI Search, Blob, Service Bus, Cosmos DB, model clients |
| `src/DocsRag.Api` | ASP.NET Core Web API |
| `src/DocsRag.Ingestion.Functions` | Azure Functions (isolated worker) for ingestion |
| `src/DocsRag.Evals` | Eval runner (console): retrieval metrics (#15), answer quality (#16), results table (#17) |
| `src/DocsRag.ServiceDefaults` | Shared OpenTelemetry, health checks, resilience |
| `src/DocsRag.AppHost` | Aspire orchestration for local development |
| `scripts/fetch-corpus.cs` | Builds the seed corpus from a pinned commit (`dotnet run scripts/fetch-corpus.cs`) |
| `scripts/ingest-local.cs` | Indexes a local folder into Azure AI Search, or counts chunks and tokens with `--dry-run` (see below) |
| `evals/` | Eval datasets (versioned JSONL) and how they were written ([evals/README.md](evals/README.md)) |
| `docs/evals/` | Eval results, one row per experiment ([docs/evals/README.md](docs/evals/README.md)) |
| `corpus/` | Documents to index: Microsoft Cloud Adoption Framework, CC BY 4.0 ([attribution](corpus/README.md)) |
| `tests/` | Unit tests (including architecture rules), integration tests, AppHost model tests and end-to-end smoke tests against Azure (xUnit v3) |

Build conventions: package versions in [`Directory.Packages.props`](Directory.Packages.props) (Central Package Management), shared build settings in [`Directory.Build.props`](Directory.Build.props) (nullable, warnings as errors, analyzers), and code style in [`.editorconfig`](.editorconfig).

## Documentation

- [docs/SPEC.md](docs/SPEC.md): specification (draft v1)
- [docs/PLAN.md](docs/PLAN.md): phased delivery plan
- [docs/adr/](docs/adr/): architecture decision records

## License

Code: MIT. The documents in `corpus/caf/` are © Microsoft Corporation, from the [Cloud Adoption Framework](https://github.com/MicrosoftDocs/cloud-adoption-framework) docs, licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) and modified as described in [corpus/README.md](corpus/README.md).
