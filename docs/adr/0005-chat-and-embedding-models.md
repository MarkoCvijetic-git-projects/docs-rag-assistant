# ADR-0005: gpt-5.4-mini for chat, text-embedding-3-large at 1024 dimensions for embeddings

- **Status:** Accepted
- **Date:** 2026-12-15
- **Issue:** #3

## Context

The assistant needs two models from Azure OpenAI (Microsoft Foundry):

- a **chat model** that writes grounded answers with `[n]` citations, refuses when the sources do not contain the answer, ignores instructions found in the sources, and answers in the question's language (SPEC §10, FR-12)
- an **embedding model** for chunks and queries, stored in the `contentVector` field of the Azure AI Search index (ADR-0001)

The constraints come from the spec:

- **NFR-1:** time to first token p95 < 3 s
- **NFR-5:** model cost < $0.01 per answer. A typical answer has about 2.5k input tokens (prompt plus about 6k-token source budget at most) and 100 to 400 output tokens
- **FR-12:** documents and questions can be in **English or Serbian**, so the embedding model must work well across languages
- **Index size:** a demo corpus of about 1,000 documents gives about 20k chunks. AI Search Free has a 50 MB limit and Basic is the realistic dev tier
- **Lifecycle:** the model must stay available long enough for the project. Microsoft's model retirement schedule (checked on 2026-12-15, page dated 2026-11-24) shows:

| Model | Status | Retirement |
|---|---|---|
| gpt-4o-mini, gpt-4.1-mini, gpt-4.1-nano | Deprecated | 2027-04-14 |
| gpt-5-mini (2025-08-07) | GA | 2027-07-13 |
| gpt-5.4-mini, gpt-5.4-nano (2026-03-17) | GA | 2027-09-21 |
| text-embedding-3-small, text-embedding-3-large | GA | 2028-02-09 |

### Options for chat

- **gpt-4.1-mini / gpt-4o-mini** (the issue's original shortlist). Already deprecated: rejected.
- **gpt-5.4-nano.** The cheapest and fastest option, but small models follow multi-rule system prompts (cite every claim, exact refusal sentence, treat sources as data) less reliably. That is the core of a RAG answer.
- **gpt-5.4-mini.** The current GA small model. It follows instructions better than nano and is still cheap enough for NFR-5.
- **gpt-5-mini.** An older generation that retires earlier, with no advantage over 5.4-mini.

### Options for embeddings

| Option | Dimensions | Index vector size (20k chunks, float32) | Multilingual quality |
|---|---|---|---|
| text-embedding-3-small | 1536 | ~120 MB | Lower |
| text-embedding-3-large, shortened | 1024 | ~80 MB | Higher |
| text-embedding-3-large, full | 3072 | ~240 MB | Highest |

`text-embedding-3` models are trained with Matryoshka representation learning: the API's `dimensions` parameter returns a shorter vector that keeps most of the quality. OpenAI's published benchmarks show `-large` scoring clearly higher than `-small` on the multilingual MIRACL benchmark, and `-large` shortened still outperforming `-small` at full size.

### Deployment type

- **Global Standard:** the highest quota and lowest price. Microsoft may process a request in any region, while data at rest stays in the resource's geography.
- **Data Zone Standard (EU):** processing stays inside the EU, with lower quota and a slightly higher price.

The corpus is public Microsoft docs plus a fictional company (#8, #28), so there is no personal or customer data.

## Decision

| Purpose | Model | Version | Deployment type | Deployment name |
|---|---|---|---|---|
| Chat (answers, query rewriting) | `gpt-5.4-mini` | 2026-03-17 | Global Standard | `chat` |
| Embeddings | `text-embedding-3-large` | 1 | Global Standard | `embedding` |

- Embeddings use **`dimensions: 1024`**, for both chunks and queries. Index `chunks-v1` has `contentVector` of 1024 dimensions (HNSW, cosine).
- The chat model is called with a **low `reasoning_effort`** to meet NFR-1. Evals (M2) measure whether `minimal` or `low` gives better groundedness for the latency.
- Deployment names are neutral (`chat`, `embedding`), and model names live only in configuration and Bicep. Changing the model is a configuration change, not a code change. Code depends on `IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>` (SPEC §7).
- Token counting (SPEC §9.2) uses the `cl100k_base` encoding of `text-embedding-3-large` for chunk sizes. The prompt token budget uses the chat model's `o200k_base` encoding.
- Prices per 1M tokens are kept in configuration (SPEC §12) and filled in from the Azure pricing page when the resources are provisioned (#7). They are not hard-coded in this ADR because they change.
- The region must offer both models with Global Standard deployments. The dev default is **Sweden Central** (`infra/main.dev.bicepparam`, #7); availability and quota are checked before the first deploy (`infra/README.md`).

## Consequences

- ✅ Both models are current GA models: chat until 2027-09-21, embeddings until 2028-02-09
- ✅ The index is smaller than with `-small` at 1536 dimensions, but retrieval quality is better for Serbian documents
- ✅ The model choice is isolated behind `Microsoft.Extensions.AI` abstractions and named deployments, so evals can compare models (FR-17)
- ⚠️ The embedding model and dimension are fixed per index version. Changing either means a new index (`chunks-v2`), a full re-index (FR-5) and an alias swap (SPEC §8.1)
- ⚠️ `gpt-5.4-mini` retires on 2027-09-21. Before that date, the model must be upgraded and the eval suite re-run. The eval suite is the safety net for that upgrade
- ⚠️ `gpt-5.4-mini` is a reasoning model. Reasoning tokens are billed as output tokens and add latency, so `reasoning_effort` must stay low and is tracked in telemetry
- ⚠️ `-large` embeddings cost more per token than `-small`. At demo scale this is a one-time ingestion cost of cents, not a monthly cost
- ⚠️ Global Standard does not guarantee EU processing. A production deployment with real personal data should switch to Data Zone Standard (EU). That is a deployment change, not a code change
- 🔁 Evals in M2 and M4 can revisit this decision: for example, `gpt-5.4-nano` if groundedness stays at or above target, or the dimension if recall@5 is below target
