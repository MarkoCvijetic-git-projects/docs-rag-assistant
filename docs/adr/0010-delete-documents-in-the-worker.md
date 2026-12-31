# ADR-0010: The worker deletes documents, not the API

- **Status:** Accepted
- **Date:** 2026-12-31
- **Issue:** #21

## Context

Deleting a document has to remove four things: its chunks in Azure AI Search, its files in Blob Storage, its metadata in Cosmos DB, and any work on it that is still queued. If chunks stay behind, chat keeps answering from a document that its owner deleted.

There is no transaction across these services, so a delete can stop halfway. The API may only read the search index (SPEC §6); the ingestion worker writes it.

## Decision

- `DELETE /api/documents/{id}` sets the status `Deleting`, sends a `Delete` message to the `ingestion` queue and returns **`202 Accepted`**.
- The worker deletes the chunks, then the files, then the metadata. The metadata goes last, so a delete that stopped can be repeated.
- A message that fails 5 times leaves the document in `Deleting` with an error. Deleting it again sends a new message.
- Work on a document that is being deleted stops, and removes the chunks it has already written.

## Alternatives considered

- **The API deletes everything and returns `204`.** Simpler, and the chunks are gone when the request ends. But the part that users can reach would get write access to the whole index, and after a failure the user would have to repeat the delete.

## Consequences

- ✅ The API keeps read-only access to the index
- ✅ Retries and the dead-letter queue work for deletes as they do for ingestion
- ⚠️ Answers can use the document until the worker handles the message: normally seconds, longer when the queue is full
- ⚠️ The client has to handle `202` and the status `Deleting`. The document gives `404` when it is gone
