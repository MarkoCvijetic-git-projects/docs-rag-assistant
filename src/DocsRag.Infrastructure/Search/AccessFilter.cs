using DocsRag.Domain.Documents;

namespace DocsRag.Infrastructure.Search;

public static class AccessFilter
{
    public static string Build(IEnumerable<string> userGroups)
    {
        ArgumentNullException.ThrowIfNull(userGroups);

        var groups = userGroups
            .Append(AccessGroups.Everyone)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var group in groups)
        {
            if (!Guid.TryParseExact(group, "D", out _) && group != AccessGroups.Everyone)
            {
                throw new ArgumentException($"'{group}' is not a group object ID.", nameof(userGroups));
            }
        }

        groups.Sort(StringComparer.Ordinal);

        return $"isActive eq true and allowedGroups/any(g: search.in(g, '{string.Join(',', groups)}', ','))";
    }
}
