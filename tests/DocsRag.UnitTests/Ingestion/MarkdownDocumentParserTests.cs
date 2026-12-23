using System.Text;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Parsing;

namespace DocsRag.UnitTests.Ingestion;

public class MarkdownDocumentParserTests
{
    [Fact]
    public void Parse_DropsLinkReferenceDefinitionsBetweenBlocks()
    {
        const string markdown = "# Guide\n\nSee [the docs][docs].\n\n[docs]: https://example.com\n\nMore text.\n\n> Quoted [link][q].\n>\n> [q]: https://example.com/q\n";

        var section = Assert.Single(MarkdownDocumentParser.Parse(markdown, "guide.md").Sections);

        Assert.Equal("See the docs.\n\nMore text.\n\nQuoted link.", section.Text);
    }

    [Fact]
    public void Parse_FrontMatter_GivesTitleAndSourceUrl()
    {
        const string markdown = """
            ---
            title: "Automation"
            description: "Overview of automation."
            source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/ready/considerations/automation
            ---

            # Automation

            Intro text.
            """;

        var document = MarkdownDocumentParser.Parse(markdown, "automation.md");

        Assert.Equal("Automation", document.Title);
        Assert.Equal("https://learn.microsoft.com/azure/cloud-adoption-framework/ready/considerations/automation", document.SourceUrl);
        Assert.Equal(SourceType.Markdown, document.SourceType);
        var section = Assert.Single(document.Sections);
        Assert.Equal("Intro text.", section.Text);
    }

    [Fact]
    public void Parse_H1MatchingTitle_IsNotPartOfHeadingPath()
    {
        const string markdown = """
            # Employee Handbook

            ## Leave

            Leave text.
            """;

        var document = MarkdownDocumentParser.Parse(markdown, "handbook.md");

        Assert.Equal("Employee Handbook", document.Title); // from the H1, as there is no front matter
        Assert.Equal(["Leave"], Assert.Single(document.Sections).Headings);
    }

    [Fact]
    public void Parse_NoFrontMatterAndNoH1_UsesFileNameAsTitle()
    {
        var document = MarkdownDocumentParser.Parse("Just text.", "annual-leave.md");

        Assert.Equal("annual-leave", document.Title);
        Assert.Null(document.SourceUrl);
    }

    [Fact]
    public void Parse_HeadingLevels_BuildHeadingPaths()
    {
        const string markdown = """
            # Handbook

            Intro.

            ## Leave

            Leave text.

            ### Annual leave

            Annual text.

            ### Sick leave

            Sick text.

            ## Pay

            Pay text.
            """;

        var document = MarkdownDocumentParser.Parse(markdown, "handbook.md");

        Assert.Equal(
            ["", "Leave", "Leave > Annual leave", "Leave > Sick leave", "Pay"],
            document.Sections.Select(s => s.HeadingPath));
        Assert.Equal(
            ["Intro.", "Leave text.", "Annual text.", "Sick text.", "Pay text."],
            document.Sections.Select(s => s.Text));
    }

    [Fact]
    public void Parse_HeadingWithoutOwnText_ProducesNoEmptySection()
    {
        const string markdown = """
            ## Leave

            ### Annual leave

            Annual text.
            """;

        var section = Assert.Single(MarkdownDocumentParser.Parse(markdown, "x.md").Sections);

        Assert.Equal("Leave > Annual leave", section.HeadingPath);
    }

    [Fact]
    public void Parse_InlineMarkup_IsRemoved()
    {
        const string markdown = """
            Use **bold**, *italic*, `code`, a [link](https://example.com) and ![a diagram](img.png) &amp; more.
            A soft line break becomes a space.
            """;

        var section = Assert.Single(MarkdownDocumentParser.Parse(markdown, "x.md").Sections);

        Assert.Equal("Use bold, italic, code, a link and a diagram & more. A soft line break becomes a space.", section.Text);
    }

    [Fact]
    public void Parse_Lists_KeepMarkersAndNesting()
    {
        const string markdown = """
            - First
            - Second
              1. Step one
              2. Step two

            3. Three
            4. Four
            """;

        var section = Assert.Single(MarkdownDocumentParser.Parse(markdown, "x.md").Sections);

        Assert.Equal(
            """
            - First
            - Second
              1. Step one
              2. Step two

            3. Three
            4. Four
            """.ReplaceLineEndings("\n"),
            section.Text);
    }

    [Fact]
    public void Parse_PipeTable_BecomesRowsOfCells()
    {
        const string markdown = """
            | Area | Owner |
            |---|---|
            | **Network** | Platform team |
            | Identity | Security team |
            """;

        var section = Assert.Single(MarkdownDocumentParser.Parse(markdown, "x.md").Sections);

        Assert.Equal("Area | Owner\nNetwork | Platform team\nIdentity | Security team", section.Text);
    }

    [Fact]
    public void Parse_FencedCode_IsKeptWholeAndHashLinesAreNotHeadings()
    {
        const string markdown = """
            ## Script

            ```bash
            # not a heading
            az group list
            ```
            """;

        var section = Assert.Single(MarkdownDocumentParser.Parse(markdown, "x.md").Sections);

        Assert.Equal("Script", section.HeadingPath);
        Assert.Equal("```bash\n# not a heading\naz group list\n```", section.Text);
    }

    [Fact]
    public void Parse_ParagraphsInOneSection_AreSeparatedByABlankLine()
    {
        const string markdown = """
            First paragraph.

            Second paragraph.
            """;

        var section = Assert.Single(MarkdownDocumentParser.Parse(markdown, "x.md").Sections);

        Assert.Equal("First paragraph.\n\nSecond paragraph.", section.Text);
    }

    [Fact]
    public async Task ParseAsync_ReadsStreamWithoutDisposingIt()
    {
        var parser = new MarkdownDocumentParser();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("# Пословник\n\nТекст на српском."));

        var document = await parser.ParseAsync(stream, "x.md", TestContext.Current.CancellationToken);

        Assert.Equal("Пословник", document.Title);
        Assert.Equal("Текст на српском.", Assert.Single(document.Sections).Text);
        Assert.True(stream.CanRead); // the caller still owns the stream
    }
}
