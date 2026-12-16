using DocsRag.Domain.Documents;

namespace DocsRag.Infrastructure.Search;

/// <summary>
/// Builds the mandatory filter of every search query (SPEC §10.1, ADR-0002):
/// only the active version of a document, and only documents shared with one of the user's groups or with everyone.
/// </summary>
public static class AccessFilter
{
    /// <summary>
    /// <c>isActive eq true and allowedGroups/any(g: search.in(g, '&lt;groups&gt;', ','))</c>.
    /// <para>
    /// The group values are put inside an OData string, so a value containing a quote or the delimiter could change
    /// the meaning of the filter (filter injection), for example a crafted "group" that closes the string and adds
    /// <c>or true</c>. Groups come from the user's token, but the filter is the security boundary, so it does not trust
    /// its input: every value must be a GUID (an Entra object ID) or the "everyone" value. Neither can contain a quote
    /// or a comma, so no escaping is needed and nothing else is accepted.
    /// </para>
    /// </summary>
    public static string Build(IEnumerable<string> userGroups)
    {
        ArgumentNullException.ThrowIfNull(userGroups);

        var groups = userGroups
            .Append(AccessGroups.Everyone) // every user may see documents shared with everyone
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var group in groups)
        {
            if (!Guid.TryParseExact(group, "D", out _) && group != AccessGroups.Everyone)
            {
                throw new ArgumentException($"'{group}' is not a group object ID.", nameof(userGroups));
            }
        }

        // Sorted, so the same groups always give the same filter text: easier to read in logs and to compare in tests.
        groups.Sort(StringComparer.Ordinal);

        // search.in is the efficient form for many values: a user can be in hundreds of groups, and a chain of
        // "g eq 'a' or g eq 'b' ..." is slower and runs into the filter's clause limits.
        return $"isActive eq true and allowedGroups/any(g: search.in(g, '{string.Join(',', groups)}', ','))";
    }
}
