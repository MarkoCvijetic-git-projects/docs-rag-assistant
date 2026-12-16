using System.Security.Cryptography;
using System.Text;

namespace DocsRag.Domain.Documents;

/// <summary>
/// Document IDs are GUIDs (SPEC §8.2). An uploaded document gets a new random one; a document that comes from a
/// fixed source, such as a file of the seed corpus, gets one derived from its name, so indexing the same file again
/// produces the same ID, and with it the same chunk keys.
/// </summary>
public static class DocumentId
{
    /// <summary>A new random ID, for an uploaded document.</summary>
    public static string New() => Format(Guid.NewGuid());

    /// <summary>
    /// The same ID for the same name, every time and on every machine, e.g. for <c>caf/ready/landing-zone/index.md</c>.
    /// The name is hashed with SHA-256 and the first 16 bytes become the GUID. Collisions are not a practical concern.
    /// </summary>
    public static string FromName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
        return Format(new Guid(hash.AsSpan(0, 16)));
    }

    // "D" format: 32 hex digits with hyphens. Only letters, digits and '-', so it is a valid part of a chunk key.
    private static string Format(Guid id) => id.ToString("D");
}
