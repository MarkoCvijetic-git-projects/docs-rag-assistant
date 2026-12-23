using System.IO.Compression;
using System.Text;
using DocsRag.Application.Documents;
using DocsRag.Domain.Documents;

namespace DocsRag.UnitTests.Documents;

public class UploadedFileTests
{
    [Theory]
    [InlineData("a.md", "text/markdown", SourceType.Markdown)]
    [InlineData("A.MD", "text/plain; charset=utf-8", SourceType.Markdown)]
    [InlineData("a.md", null, SourceType.Markdown)]
    [InlineData("a.pdf", "application/pdf", SourceType.Pdf)]
    [InlineData("a.docx", "application/octet-stream", SourceType.Docx)]
    public async Task Check_AcceptsSupportedFiles(string name, string? contentType, SourceType expected)
    {
        var (sourceType, _, error) = await CheckAsync(name, contentType, Content(expected));

        Assert.Null(error);
        Assert.Equal(expected, sourceType);
    }

    [Theory]
    [InlineData("a.exe", null)]
    [InlineData("md", null)]
    [InlineData(".md", null)]
    [InlineData("a.md", "application/pdf")]
    [InlineData("a.md\n.md", null)]
    public async Task Check_RejectsWrongNamesAndContentTypes(string name, string? contentType) =>
        Assert.NotNull((await CheckAsync(name, contentType, "# Text"u8.ToArray())).Error);

    [Theory]
    [InlineData("a.pdf")]
    [InlineData("a.docx")]
    public async Task Check_RejectsRenamedText(string name) =>
        Assert.NotNull((await CheckAsync(name, null, "# Text"u8.ToArray())).Error);

    [Fact]
    public async Task Check_RejectsBinaryAndInvalidUtf8AsMarkdown()
    {
        Assert.NotNull((await CheckAsync("a.md", null, [65, 0, 66])).Error);
        Assert.NotNull((await CheckAsync("a.md", null, [65, 0xFF, 66])).Error);
    }

    [Fact]
    public async Task Check_RejectsAZipThatIsNotAWordFile() =>
        Assert.NotNull((await CheckAsync("a.docx", null, Zip("other.txt"))).Error);

    [Fact]
    public async Task Check_AllowsExactlyTheMaximumSize()
    {
        var content = Enumerable.Repeat((byte)'a', (int)UploadedFile.MaxSizeBytes).ToArray();

        Assert.Null((await CheckAsync("a.md", null, content)).Error);
        Assert.NotNull((await CheckAsync("a.md", null, [.. content, (byte)'a'])).Error);
        Assert.NotNull((await CheckAsync("a.md", null, [])).Error);
    }

    [Theory]
    [InlineData("../../secret.md", "secret.md")]
    [InlineData(@"C:\docs\leave.md", "leave.md")]
    [InlineData("leave.md", "leave.md")]
    public void SafeName_DropsFolders(string name, string expected) => Assert.Equal(expected, UploadedFile.SafeName(name));

    private static async Task<(SourceType SourceType, string ContentType, string? Error)> CheckAsync(string name, string? contentType, byte[] content)
    {
        using var stream = new MemoryStream(content);
        return await UploadedFile.CheckAsync(name, contentType, stream, TestContext.Current.CancellationToken);
    }

    private static byte[] Content(SourceType type) => type switch
    {
        SourceType.Pdf => "%PDF-1.7 ..."u8.ToArray(),
        SourceType.Docx => Zip("word/document.xml"),
        _ => Encoding.UTF8.GetBytes("# Odmor čšž"),
    };

    private static byte[] Zip(string entry)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry(entry);
        }

        return stream.ToArray();
    }
}
