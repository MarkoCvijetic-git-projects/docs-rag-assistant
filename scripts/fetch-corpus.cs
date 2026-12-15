// Builds the seed corpus (#8): the Microsoft Cloud Adoption Framework docs (CC BY 4.0) at a pinned commit,
// cleaned into plain Markdown in corpus/caf/.
//
// Run from the repo root (a .NET 10 file-based app, no project file needed):
//   dotnet run scripts/fetch-corpus.cs
//
// The same commit always gives byte-for-byte the same output, so evals that use this corpus are reproducible.
// To move to newer docs, change Commit below, run the script, and review the diff in corpus/ like any other change.

using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

const string Repo = "MicrosoftDocs/cloud-adoption-framework";
const string Commit = "2348ff3b394675f7b608efeb53f1eb741f2b9698"; // main on 2026-12-11
const string LearnBase = "https://learn.microsoft.com";
const string SiteBase = LearnBase + "/azure/cloud-adoption-framework/";

var outputDir = Path.GetFullPath(Path.Combine("corpus", "caf"));

// 1. Download the repo at the pinned commit as a tar.gz and keep only docs/**/*.md in memory.
//    A tarball avoids needing git, and a commit SHA (not a branch) cannot change under us.
Console.WriteLine($"Downloading {Repo}@{Commit[..7]} ...");
using var http = new HttpClient();
http.DefaultRequestHeaders.UserAgent.ParseAdd("docs-rag-assistant-corpus-fetcher");
await using var gzip = new GZipStream(
    await http.GetStreamAsync(new Uri($"https://codeload.github.com/{Repo}/tar.gz/{Commit}")),
    CompressionMode.Decompress);

// Key: path relative to the repo's docs/ folder, with forward slashes (e.g. "ready/landing-zone/index.md").
var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
using (var tar = new TarReader(gzip))
{
    while (await tar.GetNextEntryAsync() is { } entry)
    {
        // Entries look like "cloud-adoption-framework-<sha>/docs/ready/x.md": drop the first folder.
        var path = entry.Name[(entry.Name.IndexOf('/', StringComparison.Ordinal) + 1)..];
        if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)
            || !path.StartsWith("docs/", StringComparison.Ordinal)
            || !path.EndsWith(".md", StringComparison.Ordinal)
            || entry.DataStream is null)
        {
            continue;
        }

        using var reader = new StreamReader(entry.DataStream, Encoding.UTF8);
        files[path["docs/".Length..]] = (await reader.ReadToEndAsync()).ReplaceLineEndings("\n");
    }
}

// 2. Clean every article. Files under includes/ are not articles: they are inlined where [!INCLUDE] points to them.
var cleaner = new DocsCleaner(files, SiteBase, LearnBase);
var articles = files.Keys.Where(p => !p.StartsWith("includes/", StringComparison.Ordinal)).ToList();

if (Directory.Exists(outputDir))
{
    Directory.Delete(outputDir, recursive: true); // files removed upstream must disappear from the corpus too
}

foreach (var path in articles)
{
    var target = Path.Combine(outputDir, path.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    // UTF-8 without BOM and LF endings on every OS, so the output is identical on Windows and Linux.
    await File.WriteAllTextAsync(target, cleaner.Clean(path, Commit), new UTF8Encoding(false));
}

Console.WriteLine($"Wrote {articles.Count} articles to {Path.GetRelativePath(Environment.CurrentDirectory, outputDir)}");

/// <summary>
/// Turns Microsoft Learn (docfx) Markdown into plain Markdown that reads well as text and embeds well:
/// Learn-only syntax is converted or removed, and links become absolute so citations work outside the site.
/// </summary>
internal sealed partial class DocsCleaner(
    IReadOnlyDictionary<string, string> files,
    string siteBase,
    string learnBase)
{
    // Front matter keys worth keeping. author, ms.date, ms.topic, ms.custom… only describe the docs site.
    private static readonly string[] KeptFrontMatterKeys = ["title", "description"];

    public string Clean(string path, string commit)
    {
        var (frontMatter, body) = SplitFrontMatter(files[path]);

        body = InlineIncludes(path, body);
        body = RemoveChromelessZones(body);
        body = HtmlComment().Replace(body, "");
        body = AnchorTag().Replace(body, "");

        // :::image::: and ![alt](file): the picture is not in the corpus, but its alt text often carries meaning
        // ("Diagram that shows the phases of AI adoption: Plan, Ready, …"), so keep it as a line of text.
        // A "complex" image also has a long description between :::image::: and :::image-end:::. It is indented,
        // which plain Markdown would render as a code block, so it is unindented and kept next to the alt text.
        body = ComplexImage().Replace(body, m =>
            ImageText(m.Groups["alt"].Value) + " " + string.Join(' ', m.Groups["desc"].Value.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)));
        body = DocfxImage().Replace(body, m => ImageText(m.Groups["alt"].Value));

        // Tabs: "# [Detailed](#tab/detailed)" is a tab title, not a real H1. As a heading it would break the heading
        // path that chunks carry (SPEC §9), so it becomes a bold line. The "---" that closes a tab group is dropped:
        // right under a paragraph it would turn that paragraph into a heading.
        body = TabTitle().Replace(body, m => $"**{m.Groups["name"].Value}**");
        body = HorizontalRule().Replace(body, "");
        body = MarkdownImage().Replace(body, m => ImageText(m.Groups["alt"].Value));
        body = VideoEmbed().Replace(body, m => $"[Video]({m.Groups["url"].Value})");

        // > [!NOTE] becomes > **Note:** so the callout still reads as one in plain Markdown.
        body = Callout().Replace(body, m =>
            $"{m.Groups["prefix"].Value}**{char.ToUpperInvariant(m.Groups["kind"].Value[0])}{m.Groups["kind"].Value[1..].ToLowerInvariant()}:**");
        // > [!div class="nextstepaction"] only styles the link below it as a button.
        body = DivMarker().Replace(body, "");

        // HTML that docs use inside table cells. A table row must stay on one line, so lists become "• item".
        body = ListItemOpen().Replace(body, "• ");
        body = ListTags().Replace(body, " ");
        body = LineBreak().Replace(body, " ");
        body = SubSupTag().Replace(body, "");
        // &nbsp; keeps words together on the website; in text it is just a space.
        body = body.Replace("&nbsp;", " ", StringComparison.Ordinal);

        body = MarkdownLink().Replace(body, m => $"]({ResolveLink(path, m.Groups["url"].Value)})");

        body = ExtraBlankLines().Replace(body, "\n\n").Trim() + "\n";

        return BuildFrontMatter(frontMatter, path, commit) + "\n" + body;
    }

    // Some alt texts are wrapped in braces ("{Diagram that shows …}"), a leftover of the docs template.
    private static string ImageText(string alt) => $"*[Image: {alt.Trim().Trim('{', '}').Trim()}]*";

    private static (Dictionary<string, string> Values, string Body) SplitFrontMatter(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            return (values, text);
        }

        // The closing --- may carry trailing spaces; without one the file has no front matter after all.
        var closing = FrontMatterEnd().Match(text, 3);
        if (!closing.Success)
        {
            return (values, text);
        }

        foreach (var line in text[4..closing.Index].Split('\n'))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && !char.IsWhiteSpace(line[0]))
            {
                values[line[..colon].Trim()] = line[(colon + 1)..].Trim().Trim('"', '\'');
            }
        }

        return (values, text[(closing.Index + closing.Length)..]);
    }

    private string BuildFrontMatter(Dictionary<string, string> values, string path, string commit)
    {
        var sb = new StringBuilder("---\n");
        foreach (var key in KeptFrontMatterKeys)
        {
            if (values.TryGetValue(key, out var value) && value.Length > 0)
            {
                sb.Append(key).Append(": ").Append(YamlString(value)).Append('\n');
            }
        }

        // Where the text came from: the ingestion pipeline can show it in citations, and CC BY 4.0 requires it.
        sb.Append("source_url: ").Append(PageUrl(path)).Append('\n');
        sb.Append("source_commit: ").Append(commit).Append('\n');
        sb.Append("license: CC-BY-4.0\n");
        return sb.Append("---\n").ToString();
    }

    private static string YamlString(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <summary>[!INCLUDE [name](relative/path.md)] is replaced by the body of that file.</summary>
    private string InlineIncludes(string path, string body) =>
        Include().Replace(body, m =>
        {
            var target = Normalize(path, m.Groups["path"].Value);
            return files.TryGetValue(target, out var included) ? SplitFrontMatter(included).Body.Trim() : "";
        });

    /// <summary>
    /// ::: zone target="docs" is shown on the website; ::: zone target="chromeless" only in embedded views and
    /// repeats the same content. Keep the docs zone, drop the chromeless one, and remove the markers.
    /// </summary>
    private static string RemoveChromelessZones(string body)
    {
        body = ChromelessZone().Replace(body, "");
        return ZoneMarker().Replace(body, "");
    }

    /// <summary>
    /// Makes every link absolute: "/azure/x" and "../ready/y.md" only work on learn.microsoft.com,
    /// but a citation or a chunk is read far away from the site.
    /// </summary>
    private string ResolveLink(string path, string url)
    {
        if (url.StartsWith('#') || url.Contains("://", StringComparison.Ordinal) || url.StartsWith("mailto:", StringComparison.Ordinal))
        {
            return url;
        }

        if (url.StartsWith('/'))
        {
            return learnBase + url;
        }

        var hash = url.IndexOf('#', StringComparison.Ordinal);
        var (target, anchor) = hash >= 0 ? (url[..hash], url[hash..]) : (url, "");
        if (target.Length == 0)
        {
            return url;
        }

        var resolved = Normalize(path, target);
        return resolved.EndsWith(".md", StringComparison.Ordinal)
            ? PageUrl(resolved) + anchor
            : siteBase + resolved + anchor; // images, yml pages and other non-Markdown targets
    }

    /// <summary>"ready/landing-zone/index.md" becomes ".../ready/landing-zone/", "plan/x.md" becomes ".../plan/x".</summary>
    private string PageUrl(string path)
    {
        var withoutExtension = path[..^".md".Length];
        return withoutExtension == "index" || withoutExtension.EndsWith("/index", StringComparison.Ordinal)
            ? siteBase + withoutExtension[..^"index".Length]
            : siteBase + withoutExtension;
    }

    /// <summary>Resolves a relative link against the folder of the file that contains it ("a/b.md" + "../c.md" = "c.md").</summary>
    private static string Normalize(string fromPath, string relative)
    {
        var parts = new List<string>(fromPath.Split('/')[..^1]);
        foreach (var segment in relative.Split('/'))
        {
            if (segment == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (segment is not ("." or ""))
            {
                parts.Add(segment);
            }
        }

        return string.Join('/', parts);
    }

    // Regexes are source-generated at compile time: faster, and they are checked by the compiler.
    [GeneratedRegex(@"\n---[ \t]*(?:\n|$)")]
    private static partial Regex FrontMatterEnd();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex HtmlComment();

    [GeneratedRegex(@"<a\s+(?:name|id)=[^>]*>\s*</a>", RegexOptions.IgnoreCase)]
    private static partial Regex AnchorTag();

    [GeneratedRegex(@":::image\s+type=""complex""[^\n]*?alt-text=""(?<alt>[^""]*)""[^\n]*?:::[ \t]*\n(?<desc>.*?)\n[ \t]*:::image-end:::", RegexOptions.Singleline)]
    private static partial Regex ComplexImage();

    [GeneratedRegex(@"^#{1,6}[ \t]+\[(?<name>[^\]]+)\]\(#tab/[^)]*\)[ \t]*$", RegexOptions.Multiline)]
    private static partial Regex TabTitle();

    [GeneratedRegex(@"^---[ \t]*$", RegexOptions.Multiline)]
    private static partial Regex HorizontalRule();

    [GeneratedRegex(@":::image\b[^\n]*?alt-text=""(?<alt>[^""]*)""[^\n]*?:::")]
    private static partial Regex DocfxImage();

    [GeneratedRegex(@"!\[(?<alt>[^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownImage();

    [GeneratedRegex(@"\[!VIDEO\s+(?<url>[^\]\s]+)\]")]
    private static partial Regex VideoEmbed();

    [GeneratedRegex(@"\[!INCLUDE\s*\[[^\]]*\]\((?<path>[^)]+)\)\]")]
    private static partial Regex Include();

    [GeneratedRegex(@"(?<prefix>^[ \t]*>[ \t]*)\[!(?<kind>NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]", RegexOptions.Multiline)]
    private static partial Regex Callout();

    [GeneratedRegex(@"^[ \t]*>[ \t]*\[!div[^\]]*\][ \t]*\n", RegexOptions.Multiline)]
    private static partial Regex DivMarker();

    [GeneratedRegex(@"^[ \t]*:::[ \t]*zone\s+target=""chromeless"".*?^[ \t]*:::[ \t]*zone-end[ \t]*\n?", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex ChromelessZone();

    [GeneratedRegex(@"^[ \t]*:::[ \t]*zone(?:-end|\s+[^\n]*)?[ \t]*\n?", RegexOptions.Multiline)]
    private static partial Regex ZoneMarker();

    [GeneratedRegex(@"<li>\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ListItemOpen();

    [GeneratedRegex(@"\s*</?(?:ul|ol)>\s*|\s*</li>\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ListTags();

    [GeneratedRegex(@"(?:\s*<br\s*/?>\s*)+", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"</?(?:sub|sup)>", RegexOptions.IgnoreCase)]
    private static partial Regex SubSupTag();

    [GeneratedRegex(@"\]\((?<url>[^)\s]+)\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExtraBlankLines();
}
