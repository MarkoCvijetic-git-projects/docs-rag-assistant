using System.IO.Compression;
using System.Text;
using DocsRag.Domain.Documents;

namespace DocsRag.Application.Documents;

/// <summary>
/// Checks an uploaded file (SPEC §11, upload abuse). The extension selects the format, and then both the declared
/// content type and the content itself have to match it: a renamed file is rejected here, not in the parser.
/// </summary>
public static class UploadedFile
{
    public const long MaxSizeBytes = 20 * 1024 * 1024;

    public const int MaxFileNameLength = 200;

    private static readonly Dictionary<string, (SourceType SourceType, string ContentType)> Formats = new(StringComparer.OrdinalIgnoreCase)
    {
        [".md"] = (SourceType.Markdown, "text/markdown"),
        [".pdf"] = (SourceType.Pdf, "application/pdf"),
        [".docx"] = (SourceType.Docx, "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
    };

    /// <summary>The name without any folders. Both separators are cut on every OS, because the client may run on another one.</summary>
    public static string SafeName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..].Trim();
    }

    /// <summary>The file's format and the content type to store, or the reason it is rejected.</summary>
    public static async Task<(SourceType SourceType, string ContentType, string? Error)> CheckAsync(
        string fileName, string? declaredContentType, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var name = SafeName(fileName);
        if (name.Length > MaxFileNameLength || name.Any(char.IsControl))
        {
            return Invalid($"The file name may have at most {MaxFileNameLength} characters and no control characters.");
        }

        if (Path.GetFileNameWithoutExtension(name).Length == 0 || !Formats.TryGetValue(Path.GetExtension(name), out var format))
        {
            return Invalid("Only .md, .pdf and .docx files are supported.");
        }

        if (content.Length is 0 or > MaxSizeBytes)
        {
            return Invalid($"The file must not be empty and may have at most {MaxSizeBytes / 1024 / 1024} MB.");
        }

        if (!ContentTypeMatches(format.SourceType, format.ContentType, declaredContentType))
        {
            return Invalid($"The content type '{declaredContentType}' doesn't match a {Path.GetExtension(name)} file.");
        }

        content.Position = 0;
        var matches = format.SourceType switch
        {
            SourceType.Pdf => await IsPdfAsync(content, cancellationToken),
            SourceType.Docx => IsDocx(content),
            _ => await IsTextAsync(content, cancellationToken),
        };
        content.Position = 0;

        return matches
            ? (format.SourceType, format.ContentType, null)
            : Invalid($"The content is not a valid {Path.GetExtension(name)} file.");

        static (SourceType, string, string?) Invalid(string error) => (default, string.Empty, error);
    }

    // Browsers often don't know .md and send no type, or a generic one. The content check still applies then.
    private static bool ContentTypeMatches(SourceType sourceType, string expected, string? declared)
    {
        var type = declared?.Split(';')[0].Trim();
        return string.IsNullOrEmpty(type)
            || type.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase)
            || type.Equals(expected, StringComparison.OrdinalIgnoreCase)
            || (sourceType == SourceType.Markdown && type.Equals("text/plain", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<bool> IsPdfAsync(Stream content, CancellationToken cancellationToken)
    {
        var start = new byte[5];
        var read = await content.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken);
        return read == start.Length && start.AsSpan().SequenceEqual("%PDF-"u8);
    }

    // A .docx is a ZIP file with the text in word/document.xml. Only the list of entries is read, nothing is unpacked.
    private static bool IsDocx(Stream content)
    {
        try
        {
            using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            return zip.GetEntry("word/document.xml") is not null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    // Text has no signature: it has to be valid UTF-8 without NUL characters, which binary files practically never are.
    private static async Task<bool> IsTextAsync(Stream content, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            content, new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var buffer = new char[4096];
        try
        {
            int read;
            while ((read = await reader.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (buffer.AsSpan(0, read).Contains('\0'))
                {
                    return false;
                }
            }

            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
