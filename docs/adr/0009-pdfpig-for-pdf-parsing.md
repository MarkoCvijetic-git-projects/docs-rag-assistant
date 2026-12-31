# ADR-0009: PdfPig for PDF parsing

- **Status:** Proposed
- **Date:** 2026-12-31
- **Issue:** #20

## Context

A PDF stores letters at positions on a page. It has no paragraphs, headings or reading order, so a parser has to rebuild them. Citations need the page number, and the chunk's heading path is part of the embedded text (SPEC §9.3), so mistakes here lower retrieval quality.

Two options:

| | PdfPig (library) | Azure AI Document Intelligence, layout model |
|---|---|---|
| Where it runs | In the Function's process | Azure service |
| Price | Free | USD 10 per 1,000 pages (Sweden Central, Azure retail price list) |
| Headings | Guessed from font size and bold | Recognized by a model (`title`, `sectionHeading`) |
| Tables | Text without table structure | Rows and cells |
| Scanned pages | No | Yes (OCR) |
| Limits | Our own 20 MB upload limit | 500 MB and 2,000 pages; free tier 4 MB and the first 2 pages |
| Tests | Offline, in every CI run | Need the service or recorded responses |

Service facts are from Microsoft's documentation and price list, read on 2026-12-31.

**What was tested.** PdfPig was run on two public PDFs, and the output was read by hand:

- *NIST CSWP 29* (32 pages, made with Word): title, numbered headings and pages are right. The large tables in the appendix lose their columns.
- *arXiv 2005.11401* (19 pages, LaTeX): title and main headings are right. Text inside figures and formulas becomes noise, words hyphenated at a line end stay split, and bold sub-headings are not found because the font's name doesn't say "bold".

Each took under 2 seconds. **Document Intelligence was not run**, because this project has no Azure resources to run it on. Its column describes what the documentation promises, not a measured result.

## Decision

Use **PdfPig** for all PDFs, behind `IDocumentParser`.

The expected documents are handbooks and policies exported from Word, which PdfPig handles well. It keeps ingestion free, testable offline and without another service that receives the documents.

## Consequences

- ✅ No cost per page, no extra resource, identity or quota
- ✅ The parser is covered by unit tests that run in CI
- ⚠️ A scanned PDF ends as `Failed`, with a message that says why
- ⚠️ Complex tables lose their structure, so questions about table cells may get worse answers
- ⚠️ Heading detection is a guess. A wrong heading gives a chunk a wrong heading path, but no text is lost
- 🔁 Revisit when users need scanned documents, or when evals show wrong answers from PDF tables. Document Intelligence would then be another `IDocumentParser`; chunking and indexing would not change
