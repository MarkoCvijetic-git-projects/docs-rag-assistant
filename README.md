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

## Documentation

- [docs/SPEC.md](docs/SPEC.md): specification (draft v1)
- [docs/PLAN.md](docs/PLAN.md): phased delivery plan
- [docs/adr/](docs/adr/): architecture decision records

## License

MIT
