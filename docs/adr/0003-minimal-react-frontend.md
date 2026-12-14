# ADR-0003: Minimal React SPA as the frontend

- **Status:** Accepted
- **Date:** 2026-12-14

## Context

The project is backend-focused, but a demo needs a usable UI for signing in, chatting with streamed answers and clickable citations, giving 👍/👎 feedback and uploading documents.

The options considered were React, Blazor, and the API alone with Scalar.

## Decision

Build a **minimal React (Vite + TypeScript) SPA**:

- sign-in with MSAL.js (Entra ID), calling the API with a bearer token
- chat that consumes the SSE stream and renders citations
- feedback buttons and a simple upload page

The SPA is orchestrated by .NET Aspire locally and hosted on Azure Static Web Apps.

## Consequences

- ✅ React is already part of the author's experience, so the UI costs little time
- ✅ Keeps the API a clean, standalone contract that other clients can use
- ⚠️ A second toolchain (Node) is needed in CI
- The UI is kept deliberately small, with no design system work
