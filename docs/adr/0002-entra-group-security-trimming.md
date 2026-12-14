# ADR-0002: Entra ID groups for document-level security trimming

- **Status:** Accepted
- **Date:** 2026-12-14

## Context

Some documents must be visible only to some departments, for example HR policies to HR. The assistant must **never** retrieve a chunk that the caller is not allowed to see. Filtering after the LLM call is not enough, because the content would already be in the prompt.

The options considered were Entra ID security groups and App Roles (such as `HR.Read`).

## Decision

Use **Entra ID security groups** with **security trimming at retrieval time**:

- Each document is assigned a list of allowed group object IDs at upload. Every chunk inherits it as the `allowedGroups` field in the search index
- The API validates the user's JWT, reads the `groups` claim and handles groups overage by calling Microsoft Graph `getMemberGroups`
- Every search query carries a filter `allowedGroups/any(g: search.in(g, '<user groups>'))`. Documents without restrictions use a well-known "everyone" value
- The filter is applied in a single place, the retriever, and is covered by tests that prove a non-HR user never gets HR chunks

App Roles stay in use for **application permissions** such as `Documents.Upload` and `Evals.Run`. They do not control which document content a user can see.

## Consequences

- ✅ Matches Microsoft's recommended security-trimming pattern for Azure AI Search
- ✅ Access is managed in Entra ID: adding a user to a group grants access with no re-indexing
- ⚠️ Changing a document's groups means updating all of its chunks
- ⚠️ Groups overage (more than 200 groups) must be handled, and group lookups should be cached briefly
