using DocsRag.Domain.Documents;

namespace DocsRag.Infrastructure.Parsing;

/// <summary>
/// Collects headings and text in document order and splits them into sections, one per heading. Shared by the parsers,
/// so a heading path means the same thing in every format.
/// </summary>
internal sealed class SectionBuilder
{
    // Open headings from the outermost to the current one, e.g. [(1, "Handbook"), (2, "Leave"), (3, "Annual leave")].
    private readonly List<(int Level, string Text)> _open = [];
    private readonly List<(int Level, string Text)> _headings = [];
    private readonly List<string> _body = [];
    private readonly List<((int Level, string Text)[] Path, string Text, int? Page)> _sections = [];
    private int? _page;

    /// <summary>The text of the first heading 1, or null when there is none.</summary>
    public string? FirstTopHeading => _headings.Find(h => h.Level == 1).Text;

    /// <summary>The heading 1, when the document has exactly one. Several are chapters, and none of them is the title.</summary>
    public string? OnlyTopHeading => _headings.Where(h => h.Level == 1).Distinct().Count() == 1 ? FirstTopHeading : null;

    /// <summary>Starts a page. A section never spans two pages, so each one has an exact page number for citations.</summary>
    public void StartPage(int number)
    {
        Flush();
        _page = number;
    }

    public void AddHeading(int level, string text)
    {
        Flush();

        // A new heading closes every open heading at the same or a deeper level:
        // after "## Leave / ### Annual leave", a "## Pay" replaces both with "Pay".
        _open.RemoveAll(h => h.Level >= level);
        _open.Add((level, text));
        _headings.Add((level, text));
    }

    public void AddText(string text)
    {
        if (text.Length > 0)
        {
            _body.Add(text);
        }
    }

    /// <summary>
    /// The sections. A heading 1 that repeats the title is left out of the paths: the title is stored separately, and the
    /// embedded text is "{title} > {headingPath}" (SPEC §9.3), so keeping it would repeat it.
    /// </summary>
    public IReadOnlyList<DocumentSection> Build(string title)
    {
        Flush();
        return
        [
            .. _sections.Select(s => new DocumentSection(
                [.. s.Path.Where(h => !(h.Level == 1 && string.Equals(h.Text, title, StringComparison.OrdinalIgnoreCase))).Select(h => h.Text)],
                s.Text,
                s.Page)),
        ];
    }

    private void Flush()
    {
        if (_body.Count == 0)
        {
            return; // a heading directly followed by a sub-heading has no text of its own; its name lives on in the sub-heading's path
        }

        _sections.Add(([.. _open], string.Join("\n\n", _body), _page));
        _body.Clear();
    }
}
