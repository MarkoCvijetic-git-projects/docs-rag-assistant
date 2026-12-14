# Delivery plan

The work is delivered in phases, from the simplest version that works end to end to the full production version. Each phase is a GitHub milestone, and each task is an issue.

Principle: **measure first, then optimize.** M1 builds a working baseline, M2 adds the evals, and every later change is compared against those numbers.

## M0 - Foundation

Spec, solution skeleton, local dev with Aspire, CI. Nothing AI yet.

- Write docs/SPEC.md
- ADR-0004: Store for document metadata, conversations and feedback
- ADR-0005: Chat and embedding model selection
- Solution skeleton (.NET 10, Clean Architecture)
- Local development with .NET Aspire
- CI pipeline with GitHub Actions

## M1 - Walking skeleton (end-to-end RAG)

The simplest version that works end to end: Markdown in, answer with citations out. No auth, no Functions, no streaming.

- Provision dev Azure OpenAI and AI Search (manual/Bicep-lite)
- Seed corpus: public Microsoft docs (Markdown)
- Markdown parsing and baseline fixed-size chunking
- Embeddings and indexing into Azure AI Search
- Vector retrieval behind IRetriever
- Grounded answer generation with citations
- End-to-end smoke test

## M2 - Evals baseline

Measure before optimizing. Every later change is compared against these numbers.

- Eval dataset v1 (golden questions)
- Retrieval metrics: recall@k, MRR, nDCG
- Answer quality metrics (groundedness, relevance, correctness, refusal)
- Eval reporting and baseline in docs/evals

## M3 - Ingestion pipeline on Azure

Real document upload, asynchronous processing with Functions and Service Bus, PDF and Word support.

- Document upload API
- Ingestion Function: queue-triggered processing
- PDF and Word parsers
- Delete and re-index documents

## M4 - Retrieval quality

Experiments driven by evals. Each change lands with before/after numbers.

- Structure-aware chunking (headings / sections)
- Hybrid search (BM25 + vector, RRF)
- Semantic ranker (reranking)
- Query rewriting for follow-up questions
- Document what didn't work

## M5 - Security and access control

Entra ID authentication and group-based security trimming (ADR-0002), with a fictional company corpus to prove it.

- Entra ID app registrations and API authentication
- Fictional company corpus with departments
- Security trimming in retrieval
- Access control tests (no leakage)
- Prompt injection and content safety

## M6 - Chat experience and feedback

Streaming, conversations, React UI, thumbs up/down.

- Streaming answers over SSE
- Conversation history
- Feedback on answers
- React SPA: sign-in, chat, citations, feedback, upload

## M7 - Production on Azure

Everything deployed with Bicep, Managed Identity, observability and cost control.

- Bicep: full infrastructure
- Deploy pipeline with GitHub Actions (OIDC)
- OpenTelemetry for GenAI + Application Insights
- Token usage and cost tracking
- Rate limiting and resilience

## M8 - Showcase

Make the project presentable for interviews and the CV.

- README: architecture, decisions, eval results
- Demo: screenshots / short video
- CV and LinkedIn update

