using System.IO.Compression;
using System.Text;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Parsing;

namespace DocsRag.UnitTests.Ingestion;

/// <summary>The files are written as XML, not with the library that reads them, so the tests show what Word stores.</summary>
public class DocxDocumentParserTests
{
    private const string Styles = """
        <w:style w:type="paragraph" w:styleId="Naslov"><w:name w:val="Title"/></w:style>
        <w:style w:type="paragraph" w:styleId="Naslov1"><w:name w:val="heading 1"/><w:pPr><w:outlineLvl w:val="0"/></w:pPr></w:style>
        <w:style w:type="paragraph" w:styleId="Naslov2"><w:name w:val="heading 2"/></w:style>
        <w:style w:type="paragraph" w:styleId="Contoso"><w:name w:val="Contoso Heading"/><w:basedOn w:val="Naslov2"/></w:style>
        <w:style w:type="paragraph" w:styleId="Lista"><w:name w:val="List Bullet"/><w:pPr><w:numPr><w:numId w:val="1"/></w:numPr></w:pPr></w:style>
        <w:style w:type="paragraph" w:styleId="TOC1"><w:name w:val="toc 1"/></w:style>
        """;

    [Fact]
    public async Task Parse_HeadingStyles_BecomeTheHeadingPath()
    {
        var document = await ParseAsync(
            P("Employee Handbook", "Naslov") + P("Leave", "Naslov1") + P("General rules.")
            + P("Annual leave", "Naslov2") + P("25 days.") + P("Sick leave", "Contoso") + P("Tell your manager.")
            + P("Travel", "Naslov1") + P("Book early."));

        Assert.Equal(("Employee Handbook", SourceType.Docx), (document.Title, document.SourceType));
        Assert.Equal(
            [("Leave", "General rules."), ("Leave > Annual leave", "25 days."), ("Leave > Sick leave", "Tell your manager."), ("Travel", "Book early.")],
            document.Sections.Select(s => (s.HeadingPath, s.Text)));
        Assert.All(document.Sections, s => Assert.Null(s.Page));
    }

    [Fact]
    public async Task Parse_KeepsTablesListsAndContentControlsInOrder()
    {
        var document = await ParseAsync(
            P("Before.") + P("First", "Lista") + P("Second", "Lista")
            + $"<w:tbl><w:tr><w:tc>{P("Country")}</w:tc><w:tc>{P("Days")}</w:tc></w:tr><w:tr><w:tc>{P("Serbia")}</w:tc><w:tc>{P("20")}{P("minimum")}</w:tc></w:tr></w:tbl>"
            + $"<w:sdt><w:sdtContent>{P("After.")}</w:sdtContent></w:sdt>");

        Assert.Equal("Before.\n\n- First\n- Second\n\nCountry | Days\nSerbia | 20 minimum\n\nAfter.", Assert.Single(document.Sections).Text);
    }

    [Fact]
    public async Task Parse_LeavesOutTheTableOfContentsAndDeletedText()
    {
        var document = await ParseAsync(
            P("Leave 3", "TOC1")
            + "<w:p><w:r><w:t xml:space=\"preserve\">You have </w:t></w:r><w:del><w:r><w:delText>20</w:delText></w:r></w:del>"
            + "<w:ins><w:r><w:t>25</w:t></w:r></w:ins><w:moveFrom><w:r><w:t>moved</w:t></w:r></w:moveFrom><w:r><w:tab/><w:t>days.</w:t></w:r></w:p>");

        Assert.Equal("You have 25 days.", Assert.Single(document.Sections).Text);
    }

    [Fact]
    public async Task Parse_WithoutATitleStyle_UsesTheOnlyHeading1OrTheFileName()
    {
        var one = await ParseAsync(P("Leave policy", "Naslov1") + P("Text."));
        Assert.Equal(("Leave policy", ""), (one.Title, Assert.Single(one.Sections).HeadingPath));

        Assert.Equal("handbook", (await ParseAsync(P("Leave", "Naslov1") + P("Text.") + P("Travel", "Naslov1") + P("Text."))).Title);
    }

    [Theory]
    [InlineData("<w:p><w:r>")]
    [InlineData(null)]
    public async Task Parse_ADamagedFile_IsInvalidData(string? body)
    {
        var file = body is null ? "not a zip file"u8.ToArray() : Docx(body);
        await Assert.ThrowsAsync<InvalidDataException>(() => ParseAsync(file));
    }

    [Fact]
    public async Task Parse_AFileThatUnpacksToTooMuchText_IsInvalidData() =>
        // 60 million spaces compress to about 60 KB.
        await Assert.ThrowsAsync<InvalidDataException>(() => ParseAsync(Docx(P("Text.") + new string(' ', 60_000_000))));

    private static string P(string text, string? style = null) =>
        $"<w:p>{(style is null ? "" : $"<w:pPr><w:pStyle w:val=\"{style}\"/></w:pPr>")}<w:r><w:t>{text}</w:t></w:r></w:p>";

    private static byte[] Docx(string body)
    {
        const string Word = "application/vnd.openxmlformats-officedocument.wordprocessingml";
        const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Namespace = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";

        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add("[Content_Types].xml", $"""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Override PartName="/word/document.xml" ContentType="{Word}.document.main+xml"/>
                <Override PartName="/word/styles.xml" ContentType="{Word}.styles+xml"/></Types>
                """);
            Add("_rels/.rels", Relationship("officeDocument", "word/document.xml"));
            Add("word/_rels/document.xml.rels", Relationship("styles", "styles.xml"));
            Add("word/styles.xml", $"<w:styles {Namespace}>{Styles}</w:styles>");
            Add("word/document.xml", $"<w:document {Namespace}><w:body>{body}</w:body></w:document>");

            void Add(string path, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(xml);
            }
        }

        return file.ToArray();

        static string Relationship(string type, string target) =>
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + $"<Relationship Id=\"r1\" Type=\"{Relationships}/{type}\" Target=\"{target}\"/></Relationships>";
    }

    private static Task<ParsedDocument> ParseAsync(string body) => ParseAsync(Docx(body));

    private static async Task<ParsedDocument> ParseAsync(byte[] file)
    {
        using var content = new MemoryStream(file);
        return await new DocxDocumentParser().ParseAsync(content, "handbook.docx", TestContext.Current.CancellationToken);
    }
}
