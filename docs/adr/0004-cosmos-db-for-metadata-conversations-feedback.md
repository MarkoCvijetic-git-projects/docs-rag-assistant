# ADR-0004: Azure Cosmos DB (NoSQL, serverless) for metadata, conversations and feedback

- **Status:** Accepted
- **Date:** 2026-12-14
- **Issue:** #2

## Context

The search index (ADR-0001) holds only chunks. The application also needs to persist:

- **documents**: owner, allowed groups, versions, processing status (SPEC §8.2)
- **conversations and messages**: chat history for follow-up questions (FR-10, FR-11)
- **feedback**: 👍/👎 per answer, with the question, answer, retrieved chunk ids and config version (FR-13 to FR-15)

The access patterns, by frequency, are:

1. Load or append the messages of *one user's* conversation (every chat request)
2. List *one user's* conversations
3. Read and update *one document's* status (ingestion, several writes per document)
4. List documents visible to the caller (UI, occasional)
5. Admin report of feedback across all users (rare)

The scale is a demo: about 1,000 documents, tens of users, thousands of messages.

We considered three options:

- **Azure SQL + EF Core.** Familiar, best for reporting (JOINs), with a free serverless offer. It adds nothing new to the author's skill set, and chat history is a poor fit for normalized tables.
- **Azure Cosmos DB for NoSQL, serverless.** Conversations map naturally to JSON documents partitioned by user. It costs almost nothing at demo scale, supports Entra ID data-plane RBAC with no keys, and has an emulator for .NET Aspire. Microsoft's own RAG reference apps store chat history in it. Its weakness is cross-partition reporting.
- **Azure Table Storage.** Cheapest, but it cannot query across several properties or report well, and it adds nothing new.

## Decision

Use **Azure Cosmos DB for NoSQL in serverless mode**: one database, `docsrag`, with two containers.

### Container `documents` (partition key `/id`)

The partition key is the document's own ID: one document per logical partition.

```json
{
  "id": "6f1c...",
  "type": "document",
  "title": "Employee Handbook",
  "ownerUserId": "<entra oid>",
  "allowedGroups": ["<group oid>"],
  "activeVersion": 2,
  "versions": [
    { "version": 1, "blobPath": "...", "contentHash": "...", "status": "Indexed", "chunkCount": 41, "uploadedAt": "..." },
    { "version": 2, "blobPath": "...", "contentHash": "...", "status": "Indexed", "chunkCount": 44, "embeddingTokens": 21890, "uploadedAt": "..." }
  ],
  "createdAt": "...",
  "_etag": "..."
}
```

- Status updates from the ingestion Function are point reads and writes on the document's ID (the cheapest operations, about 1 RU for a point read).
- Versions are embedded because there are few per document and they are always read together.
- Concurrent status updates use **optimistic concurrency** (`IfMatchEtag`), so a retried message cannot overwrite a newer status.
- Listing visible documents is a cross-partition query: `WHERE EXISTS(SELECT VALUE g FROM g IN c.allowedGroups WHERE ARRAY_CONTAINS(@userGroups, g))`. This is acceptable at demo scale.

### Container `conversations` (partition key `/userId`)

The container holds two item types, separated by `type`:

```json
{ "id": "c-123", "type": "conversation", "userId": "<oid>", "title": "Annual leave", "createdAt": "...", "updatedAt": "..." }
{ "id": "m-456", "type": "message", "userId": "<oid>", "conversationId": "c-123", "role": "assistant",
  "content": "...", "answered": true, "citations": [ ... ], "retrievedChunkIds": [ ... ],
  "configVersion": "answer.v1|hybrid|k5", "usage": { "inputTokens": 2350, "outputTokens": 120 },
  "feedback": { "rating": "down", "comment": "...", "createdAt": "..." }, "createdAt": "..." }
```

- Every chat request touches a single partition, the user's, so queries stay cheap. Users can never reach each other's data, even through a bug in a query.
- Feedback is **embedded in the message**, because it is 1:1 with the message and written once (upsert).
- The admin feedback report is a cross-partition query (`type = 'message' AND IS_DEFINED(c.feedback)`). It runs rarely and is fine at this scale. If reporting grows, the change feed can project feedback into a separate store.
- A default TTL (for example 180 days, configurable) limits how long conversation history is kept.

### Access

- The application uses the **`Microsoft.Azure.Cosmos` SDK directly**, not the EF Core Cosmos provider, behind repository interfaces in the Application layer (`IDocumentRepository`, `IConversationRepository`). This makes partition keys, request units and ETags explicit, which is the point of learning Cosmos DB.
- **No keys**: `disableLocalAuth: true`. Each Managed Identity gets the Cosmos DB built-in data-plane role it needs: the API reads and writes both containers, and the ingestion identity reads and writes `documents`.
- **Local development**: .NET Aspire runs the Cosmos DB emulator (`AddAzureCosmosDB(...).RunAsEmulator()`). The emulator's well-known key exists only locally.

## Consequences

- ✅ New, in-demand skill on the CV: NoSQL modeling, partition keys, request units, ETags, serverless cost model
- ✅ Chat history, the hottest access pattern, is single-partition and cheap
- ✅ Near-zero idle cost (pay per request unit and storage), with no keys anywhere
- ⚠️ Reporting (feedback across users) is weaker than SQL. This is accepted at demo scale, and the change feed is the escape hatch
- ⚠️ Serverless means a single region and no guaranteed throughput, which is fine for a demo but would be revisited for production scale
- ⚠️ No foreign keys or transactions across containers. Deleting a document must clean up the blob, the chunks and the metadata through an idempotent, retryable process
- ⚠️ The emulator is heavier and slower to start than Azurite
