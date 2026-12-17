namespace DocsRag.Domain.Answers;

public sealed record Citation(
    int N,
    string DocumentId,
    string Title,
    string Section,
    int? Page,
    string? Url,
    string Snippet);
