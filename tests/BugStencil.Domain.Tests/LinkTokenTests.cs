using BugStencil.Domain.Projects;

namespace BugStencil.Domain.Tests;

public class LinkTokenTests
{
    [Fact]
    public void A_generated_token_can_be_read_back()
    {
        var token = LinkToken.Generate();

        Assert.Equal(43, token.Value.Length);
        Assert.Equal(32, token.Hash.Length);
        Assert.True(LinkToken.TryParse(token.Value, out var parsed));
        Assert.Equal(token.Hash, parsed.Hash);
    }

    [Fact]
    public void Tokens_do_not_repeat() =>
        Assert.Equal(1000, Enumerable.Range(0, 1000).Select(_ => LinkToken.Generate().Value).Distinct().Count());

    [Fact]
    public void The_secret_is_hidden_when_formatted()
    {
        var token = LinkToken.Generate();
        Assert.DoesNotContain(token.Value, $"{token}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA+AAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA AAAAAAAAAAAAAAAAAAAAA")]
    public void Anything_else_is_refused(string? text) => Assert.False(LinkToken.TryParse(text, out _));
}
