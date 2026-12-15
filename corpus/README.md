# corpus

Documents the assistant indexes and answers from. See [ADR-0006](../docs/adr/0006-seed-corpus-cloud-adoption-framework.md).

| Folder | Source | Files | `corpus` field in the index |
|---|---|---|---|
| `caf/` | Microsoft Cloud Adoption Framework for Azure | 190 | `msdocs` |

A fictional company corpus for security trimming tests follows in M5 (#28).

## `caf/`: Microsoft Cloud Adoption Framework

- **Source:** [MicrosoftDocs/cloud-adoption-framework](https://github.com/MicrosoftDocs/cloud-adoption-framework), folder `docs/`, commit [`2348ff3`](https://github.com/MicrosoftDocs/cloud-adoption-framework/tree/2348ff3b394675f7b608efeb53f1eb741f2b9698) (2026-12-11). Published at [learn.microsoft.com/azure/cloud-adoption-framework](https://learn.microsoft.com/azure/cloud-adoption-framework/).
- **Copyright:** © Microsoft Corporation.
- **License:** [Creative Commons Attribution 4.0 International (CC BY 4.0)](https://creativecommons.org/licenses/by/4.0/). Each file also carries `source_url`, `source_commit` and `license` in its front matter.
- **Changes made** (by [`scripts/fetch-corpus.cs`](../scripts/fetch-corpus.cs)): front matter reduced to title and description plus source fields; Microsoft Learn syntax converted to plain Markdown (images replaced by their alt text, includes inlined, callouts, tabs and zones simplified, HTML in tables converted to text); relative links made absolute. Files under `docs/includes/` are inlined and not kept separately. No wording was changed.

## Regenerate

```bash
dotnet run scripts/fetch-corpus.cs
```

The output is deterministic: the same commit gives the same bytes, so `git status` shows no change unless the source commit or the cleaning rules change. To update the corpus, change `Commit` in the script, run it, review the diff, and re-run the eval baseline (ADR-0006).
