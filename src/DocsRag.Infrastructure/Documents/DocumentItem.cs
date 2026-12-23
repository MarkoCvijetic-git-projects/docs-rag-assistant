using System.Text.Json;
using System.Text.Json.Serialization;
using DocsRag.Domain.Documents;

namespace DocsRag.Infrastructure.Documents;

/// <summary>A document as stored in the Cosmos DB container <c>documents</c> (ADR-0004).</summary>
public sealed record DocumentItem(
    string Id,
    string Title,
    string OwnerUserId,
    IReadOnlyList<string> AllowedGroups,
    int? ActiveVersion,
    IReadOnlyList<DocumentVersion> Versions,
    DateTimeOffset CreatedAt)
{
    public static JsonSerializerOptions Serializer { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public string Type => "document";

    /// <summary>Status of the latest version, copied to the top level so the list can filter on it.</summary>
    public DocumentStatus Status => Versions[^1].Status;

    public static DocumentItem From(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new DocumentItem(
            document.Id, document.Title, document.OwnerUserId, document.AllowedGroups,
            document.ActiveVersion, document.Versions, document.CreatedAt);
    }

    public Document ToDocument() =>
        new(Id, Title, OwnerUserId, AllowedGroups, Versions, CreatedAt) { ActiveVersion = ActiveVersion };
}
