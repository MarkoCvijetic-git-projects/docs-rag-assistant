# docs-rag-assistant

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
- Optional: Visual Studio 2026, Rider or VS Code with C# Dev Kit

Container emulators (Azurite, Service Bus) and Azure resources are added in #5.

### Build, test, run

```bash
dotnet build DocsRag.slnx
dotnet test --solution DocsRag.slnx
dotnet run --project src/DocsRag.AppHost   # starts the API and the Aspire dashboard
```

The AppHost prints the dashboard URL (with a login token). There you can see the API's logs, traces, metrics and health.

### Solution layout

| Project | Role |
|---|---|
| `src/DocsRag.Domain` | Entities and value objects, no dependencies |
| `src/DocsRag.Application` | Use cases and ports (`IRetriever`, `IChunker`, ...) |
| `src/DocsRag.Infrastructure` | Adapters: AI Search, Blob, Service Bus, Cosmos DB, model clients |
| `src/DocsRag.Api` | ASP.NET Core Web API |
| `src/DocsRag.Ingestion.Functions` | Azure Functions (isolated worker) for ingestion |
| `src/DocsRag.Evals` | Eval runner (console) |
| `src/DocsRag.ServiceDefaults` | Shared OpenTelemetry, health checks, resilience |
| `src/DocsRag.AppHost` | Aspire orchestration for local development |
| `tests/` | Unit tests (including architecture rules) and integration tests (xUnit v3) |

Build conventions: package versions in [`Directory.Packages.props`](Directory.Packages.props) (Central Package Management), shared build settings in [`Directory.Build.props`](Directory.Build.props) (nullable, warnings as errors, analyzers), and code style in [`.editorconfig`](.editorconfig).

## Documentation

- [docs/SPEC.md](docs/SPEC.md): specification (draft v1)
- [docs/PLAN.md](docs/PLAN.md): phased delivery plan
- [docs/adr/](docs/adr/): architecture decision records

## License

MIT
