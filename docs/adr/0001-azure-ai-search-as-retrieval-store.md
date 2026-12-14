# ADR-0001: Azure AI Search as the retrieval store

- **Status:** Accepted
- **Date:** 2026-12-14

## Context

The assistant needs to store chunk embeddings and retrieve relevant chunks for a question. The requirements are:

- hybrid retrieval (keyword + vector), because the documents contain exact terms (product names, article numbers, error codes) where vector search alone is weak
- optional reranking
- fast filtering on per-chunk metadata for access control (see ADR-0002)
- managed service with Managed Identity / RBAC and no keys

The options considered were Azure AI Search, PostgreSQL + pgvector, and an abstraction over both.

## Decision

Use **Azure AI Search** as the single retrieval store: hybrid search (BM25 + HNSW vectors, fused with RRF), the semantic ranker as an optional reranking step, and filterable `allowedGroups` collection fields for security trimming.

Code reaches it through a thin `IRetriever` interface owned by the application layer, so the retrieval strategy can vary in evals. We do not try to support several vector databases.

## Consequences

- ✅ Hybrid search, reranking and security filters come built in, so we compare *strategies* in evals rather than build infrastructure
- ✅ Fits the Azure / Managed Identity / Bicep story of the project
- ⚠️ Cost: the Free tier covers development (with limits: 3 indexes, 50 MB, no semantic ranker SLA). Basic is about $75/month, so tear it down when it is not in use
- ⚠️ Local development needs a real Azure AI Search instance because there is no emulator
