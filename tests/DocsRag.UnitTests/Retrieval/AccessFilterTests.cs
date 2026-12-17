using DocsRag.Infrastructure.Search;

namespace DocsRag.UnitTests.Retrieval;

public class AccessFilterTests
{
    private const string Hr = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";
    private const string Finance = "0a9e7c3d-8f21-4c55-9e4b-1f2a3b4c5d6e";

    [Fact]
    public void Build_NoGroups_StillAllowsEveryoneAndOnlyActiveChunks()
    {
        Assert.Equal(
            "isActive eq true and allowedGroups/any(g: search.in(g, 'everyone', ','))",
            AccessFilter.Build([]));
    }

    [Fact]
    public void Build_Groups_AreAddedSortedAndWithoutDuplicates()
    {
        var filter = AccessFilter.Build([Hr, Finance, Hr]);

        Assert.Equal(
            $"isActive eq true and allowedGroups/any(g: search.in(g, '{Finance},{Hr},everyone', ','))",
            filter);
    }

    [Theory]
    [InlineData("x', ',')) or true or search.in(g, 'x")]
    [InlineData("hr,finance")]
    [InlineData("HR")]
    [InlineData("")]
    public void Build_ValueThatIsNotAGroupId_IsRejected(string group)
    {
        Assert.Throws<ArgumentException>(() => AccessFilter.Build([group]));
    }
}
