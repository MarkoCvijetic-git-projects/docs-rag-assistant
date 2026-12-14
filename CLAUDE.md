# CLAUDE.md

Portfolio project: a RAG assistant with citations on .NET 10 and Azure. Its purpose is to add AI engineering to Marko's CV and to give him a project he can defend in interviews. Read `docs/SPEC.md`, `docs/PLAN.md` and `docs/adr/` before proposing changes.

## Communication

- Talk to Marko in **Serbian**. Keep repo content in **English**: code, comments, docs, commits, issues.
- Marko is learning this stack. Explain the *why*, and point out what an interviewer would ask.
- Work **one ticket at a time** at a slow pace. Don't start the next ticket without asking.

## Decisions

Ask before anything that is hard to change: storage, data model, auth model, models, hosting, public API contract. Record every accepted decision as an ADR in `docs/adr/` (`NNNN-kebab-title.md`: Status, Date, Context, Decision, Consequences).

## Ticket workflow

1. Branch from `main`: `<type>/<issue>-<slug>`, for example `docs/1-spec` or `feat/9-markdown-chunking`.
2. Do the work. Keep issue checkboxes and docs in sync.
3. Commit, push, and open a PR with `Closes #<issue>`.
4. **At the end of every ticket, run the `ticket-quiz` skill**: publish a quiz artifact about the architecture and how the app works, then review Marko's answers when he sends them.
5. Marko merges the PR himself. The quiz is for learning and does **not** block the merge. Never merge on his behalf unless he asks.

## GitHub

- Account: **MarkoCvijetic-git-projects**. Never use `markocvijetichemanl`.
- `gh` is at `C:\Program Files\GitHub CLI`. Set `GH_TOKEN` from `git credential fill` with `username=MarkoCvijetic-git-projects`.
- Repo: `MarkoCvijetic-git-projects/docs-rag-assistant` (public). Never commit secrets, tenant IDs or keys.
