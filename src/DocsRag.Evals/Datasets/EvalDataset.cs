using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DocsRag.Evals.Datasets;

public sealed record EvalRecord(
    string Id,
    string Question,
    IReadOnlyList<string> ExpectedSources,
    string? ReferenceAnswer,
    IReadOnlyList<string> UserGroups,
    bool ShouldAnswer,
    IReadOnlyList<string> Tags);

public sealed record EvalDataset(string Name, string Sha256, IReadOnlyList<EvalRecord> Records)
{
    public static EvalDataset Load(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var records = Encoding.UTF8.GetString(bytes)
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<EvalRecord>(line, JsonSerializerOptions.Web)
                ?? throw new InvalidDataException($"Empty record in {path}."))
            .ToList();

        return new EvalDataset(
            Path.GetFileNameWithoutExtension(path),
            Convert.ToHexStringLower(SHA256.HashData(bytes)),
            records);
    }
}
