using System.Text.Json;
using System.Text.RegularExpressions;
using DocsRag.Domain.Documents;
using DocsRag.Infrastructure.Parsing;

namespace DocsRag.UnitTests.Evals;

public partial class EvalDatasetTests
{
    private const int CopiedWordRun = 8;

    private static readonly string RepoRoot = FindRepoRoot();

    public static TheoryData<string> Datasets() => ["msdocs-qa-v1.jsonl", "unanswerable-v1.jsonl"];

    [Theory]
    [MemberData(nameof(Datasets))]
    public void Records_HaveUniqueIdsAndRequiredFields(string file)
    {
        var records = Load(file);

        Assert.NotEmpty(records);
        Assert.Equal(records.Count, records.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(records, r =>
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Question), r.Id);
            Assert.Equal([AccessGroups.Everyone], r.UserGroups);
            Assert.NotEmpty(r.Tags);
        });
    }

    [Fact]
    public void AnswerableSet_HasEnoughQuestionsWithSourcesAndReferenceAnswers()
    {
        var records = Load("msdocs-qa-v1.jsonl");

        Assert.True(records.Count >= 50, $"Expected at least 50 questions, found {records.Count}.");
        Assert.All(records, r =>
        {
            Assert.StartsWith("msdocs-", r.Id, StringComparison.Ordinal);
            Assert.True(r.ShouldAnswer, r.Id);
            Assert.NotEmpty(r.ExpectedSources);
            Assert.False(string.IsNullOrWhiteSpace(r.ReferenceAnswer), r.Id);
        });
    }

    [Fact]
    public void UnanswerableSet_HasEnoughQuestionsWithoutSources()
    {
        var records = Load("unanswerable-v1.jsonl");

        Assert.True(records.Count >= 10, $"Expected at least 10 questions, found {records.Count}.");
        Assert.All(records, r =>
        {
            Assert.StartsWith("unans-", r.Id, StringComparison.Ordinal);
            Assert.False(r.ShouldAnswer, r.Id);
            Assert.Empty(r.ExpectedSources);
            Assert.Null(r.ReferenceAnswer);
        });
    }

    [Fact]
    public void ExpectedSources_PointToExistingDocumentsAndSections()
    {
        var failures = new List<string>();

        foreach (var record in Load("msdocs-qa-v1.jsonl"))
        {
            foreach (var source in record.ExpectedSources.Select(ExpectedSource.Parse))
            {
                var path = Path.Combine(RepoRoot, "corpus", source.Path);
                if (!File.Exists(path))
                {
                    failures.Add($"{record.Id}: no file corpus/{source.Path}");
                    continue;
                }

                if (source.HeadingPath is not null && !ParseSections(source.Path).Any(s => source.Matches(s.HeadingPath)))
                {
                    failures.Add($"{record.Id}: no section '{source.HeadingPath}' in {source.Path}");
                }
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Questions_DoNotCopyLongRunsOfWordsFromTheirSources()
    {
        var failures = new List<string>();

        foreach (var record in Load("msdocs-qa-v1.jsonl"))
        {
            var sourceText = string.Join(" ", record.ExpectedSources
                .Select(ExpectedSource.Parse)
                .SelectMany(source => ParseSections(source.Path)
                    .Where(s => source.HeadingPath is null || source.Matches(s.HeadingPath))
                    .Select(s => s.Text)));
            var sourceWords = " " + string.Join(" ", Words(sourceText)) + " ";

            var questionWords = Words(record.Question);
            for (var i = 0; i + CopiedWordRun <= questionWords.Count; i++)
            {
                var run = string.Join(" ", questionWords.Skip(i).Take(CopiedWordRun));
                if (sourceWords.Contains(" " + run + " ", StringComparison.Ordinal))
                {
                    failures.Add($"{record.Id}: '{run}'");
                    break;
                }
            }
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData("caf/a.md", "caf/a.md", null)]
    [InlineData("caf/a.md#Design recommendations", "caf/a.md", "Design recommendations")]
    [InlineData("caf/a.md#Sandbox > Networking", "caf/a.md", "Sandbox > Networking")]
    public void ExpectedSource_ParsesPathAndHeadingPath(string value, string path, string? headingPath)
    {
        var source = ExpectedSource.Parse(value);

        Assert.Equal(path, source.Path);
        Assert.Equal(headingPath, source.HeadingPath);
    }

    [Theory]
    [InlineData("Other considerations > Sandbox expiration", "Other considerations > Sandbox expiration", true)]
    [InlineData("Other considerations > Sandbox expiration", "Other considerations > Sandbox expiration > Cost", true)]
    [InlineData("Other considerations > Sandbox expiration", "Other considerations > Sandbox expiration date", false)]
    [InlineData("Other considerations > Sandbox expiration", "Other considerations", false)]
    public void ExpectedSource_MatchesItsSectionAndSubsections(string expected, string chunkHeadingPath, bool matches)
    {
        Assert.Equal(matches, ExpectedSource.Parse($"caf/a.md#{expected}").Matches(chunkHeadingPath));
    }

    private static List<EvalRecord> Load(string file) =>
        File.ReadLines(Path.Combine(RepoRoot, "evals", "datasets", file))
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<EvalRecord>(line, JsonSerializerOptions.Web)!)
            .ToList();

    private static IReadOnlyList<DocumentSection> ParseSections(string corpusPath) =>
        MarkdownDocumentParser.Parse(File.ReadAllText(Path.Combine(RepoRoot, "corpus", corpusPath)), Path.GetFileName(corpusPath)).Sections;

    private static List<string> Words(string text) =>
        WordPattern().Matches(text.ToLowerInvariant()).Select(m => m.Value).ToList();

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "DocsRag.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (DocsRag.slnx) not found.");
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’-][\p{L}\p{N}]+)*")]
    private static partial Regex WordPattern();

    private sealed record EvalRecord(
        string Id,
        string Question,
        IReadOnlyList<string> ExpectedSources,
        string? ReferenceAnswer,
        IReadOnlyList<string> UserGroups,
        bool ShouldAnswer,
        IReadOnlyList<string> Tags);

    private sealed record ExpectedSource(string Path, string? HeadingPath)
    {
        public static ExpectedSource Parse(string value)
        {
            var hash = value.IndexOf('#', StringComparison.Ordinal);
            return hash < 0 ? new(value, null) : new(value[..hash], value[(hash + 1)..]);
        }

        public bool Matches(string chunkHeadingPath) =>
            HeadingPath is null
            || chunkHeadingPath == HeadingPath
            || chunkHeadingPath.StartsWith(HeadingPath + DocumentSection.HeadingSeparator, StringComparison.Ordinal);
    }
}
