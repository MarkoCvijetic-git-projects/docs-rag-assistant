namespace DocsRag.Domain.Documents;

/// <summary>
/// Values used in the <c>allowedGroups</c> field of the search index (ADR-0002).
/// </summary>
public static class AccessGroups
{
    /// <summary>
    /// Well-known value for documents without restrictions. Every query filter includes it next to the user's own
    /// Entra group IDs (SPEC §10.1), so it matches every signed-in user. It cannot clash with a real group,
    /// because Entra group IDs are GUIDs.
    /// </summary>
    public const string Everyone = "everyone";
}
