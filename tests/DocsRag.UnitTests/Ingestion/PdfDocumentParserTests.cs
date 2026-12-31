using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Parsing;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace DocsRag.UnitTests.Ingestion;

public class PdfDocumentParserTests
{
    [Fact]
    public async Task Parse_LargerLines_BecomeTheTitleAndHeadings()
    {
        var document = await ParseAsync(Pdf(
        [
            (24, 50, 780, "Employee Handbook"),
            (11, 50, 740, "This handbook is for all employees of the company."),
            (16, 50, 700, "Annual leave"),
            (11, 50, 670, "Every employee has 25 days of annual leave"),
            (11, 50, 656, "in each calendar year."),
        ]));

        Assert.Equal(("Employee Handbook", SourceType.Pdf), (document.Title, document.SourceType));
        Assert.Collection(
            document.Sections,
            s => Assert.Equal(("", "This handbook is for all employees of the company."), (s.HeadingPath, s.Text)),
            s => Assert.Equal(("Annual leave", "Every employee has 25 days of annual leave in each calendar year."), (s.HeadingPath, s.Text)));
    }

    [Fact]
    public async Task Parse_KeepsPageNumbers_AndTheHeadingOnTheNextPage()
    {
        var document = await ParseAsync(Pdf(
            [(16, 50, 780, "Remote work"), (11, 50, 740, "Employees may work from home on two days.")],
            [(11, 50, 780, "Other days need an approval from the manager.")]));

        Assert.Equal([1, 2], document.Sections.Select(s => s.Page));
        Assert.Equal("Other days need an approval from the manager.", document.Sections[1].Text);
        Assert.Equal(document.Sections[0].HeadingPath, document.Sections[1].HeadingPath);
    }

    [Fact]
    public async Task Parse_ReadsColumnsOneAfterTheOther()
    {
        var lines = new List<(double, double, double, string)>();
        for (var i = 0; i < 8; i++)
        {
            lines.Add((10, 50, 780 - (i * 13), $"left column has text number {i}"));
            lines.Add((10, 320, 780 - (i * 13), $"right column has text number {i}"));
        }

        var document = await ParseAsync(Pdf([.. lines]));

        var text = string.Join(' ', document.Sections.Select(s => s.Text));
        var left = text.IndexOf("left column has text number 7", StringComparison.Ordinal);
        Assert.True(left >= 0, text);
        Assert.True(left < text.IndexOf("right column has text number 0", StringComparison.Ordinal), text);
    }

    [Fact]
    public async Task Parse_WithSeveralTopHeadings_UsesTheMetadataTitleAndThenTheFileName()
    {
        (double, double, double, string)[] page =
        [
            (16, 50, 780, "Leave"), (11, 50, 750, "Text about leave for all employees."),
            (16, 50, 700, "Travel"), (11, 50, 670, "Text about travel for all employees."),
        ];

        Assert.Equal("Policies", (await ParseAsync(Pdf("Policies", page))).Title);
        Assert.Equal("handbook", (await ParseAsync(Pdf(page))).Title);
    }

    [Fact]
    public async Task Parse_ABoldLineInTheBodySize_IsAHeadingBelowTheLargerOnes()
    {
        var document = await ParseAsync(Pdf(
        [
            (20, 50, 780, "Employee Handbook"),
            (11, 50, 740, "*Annual leave"), // * is bold, see Pdf
            (11, 50, 710, "Every employee has 25 days of annual leave."),
        ]));

        Assert.Equal("Annual leave", Assert.Single(document.Sections).HeadingPath);
    }

    [Fact]
    public async Task Parse_AHeadingOnTwoLines_IsOneHeading()
    {
        var document = await ParseAsync(Pdf(
        [
            (20, 50, 780, "Rules for working from home"),
            (20, 50, 757, "and from other countries"),
            (11, 50, 700, "Employees may work from home on two days a week, if their manager agrees."),
        ]));

        Assert.Equal("Rules for working from home and from other countries", document.Title);
    }

    [Fact]
    public async Task Parse_LeavesOutHeadersFootersAndPageNumbers()
    {
        var pages = Enumerable.Range(1, 4).Select(i => new (double, double, double, string)[]
        {
            (9, 50, 815, "Contoso internal"),
            (11, 50, 600, $"The text of chapter {i} is here."),
            (9, 290, 25, $"Page {i} of 4"),
        });

        var document = await ParseAsync(Pdf([.. pages]));

        Assert.Equal(Enumerable.Range(1, 4).Select(i => $"The text of chapter {i} is here."), document.Sections.Select(s => s.Text));
    }

    [Fact]
    public async Task Parse_APageWithoutText_HasNoSections() =>
        Assert.Empty((await ParseAsync(Pdf([]))).Sections);

    [Fact]
    public async Task Parse_ADamagedFile_IsInvalidData() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => ParseAsync("%PDF-1.7 and nothing else"u8.ToArray()));

    private static byte[] Pdf(params (double Size, double X, double Y, string Text)[][] pages) => Pdf(null, pages);

    private static byte[] Pdf(string? title, params (double Size, double X, double Y, string Text)[][] pages)
    {
        using var builder = new PdfDocumentBuilder();
        builder.DocumentInformation.Title = title;
        var regular = builder.AddStandard14Font(Standard14Font.Helvetica);
        var bold = builder.AddStandard14Font(Standard14Font.HelveticaBold);
        foreach (var lines in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            foreach (var (size, x, y, text) in lines)
            {
                page.AddText(text.TrimStart('*'), size, new PdfPoint(x, y), text.StartsWith('*') ? bold : regular);
            }
        }

        return builder.Build();
    }

    private static async Task<ParsedDocument> ParseAsync(byte[] file)
    {
        using var content = new MemoryStream(file);
        return await new PdfDocumentParser().ParseAsync(content, "handbook.pdf", TestContext.Current.CancellationToken);
    }
}
