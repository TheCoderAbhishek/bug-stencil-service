using BugStencil.Domain.Reports;

namespace BugStencil.Domain.Tests;

public class PageUrlTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("/checkout", "/checkout")]
    [InlineData(" /checkout?card=4111#pay ", "/checkout")]
    [InlineData("/", "/")]
    [InlineData("https://shop.example.com/pay?token=secret#x", "https://shop.example.com/pay")]
    [InlineData("https://shop.example.com", "https://shop.example.com")]
    [InlineData("https://shop.example.com?q=1", "https://shop.example.com")]
    [InlineData("HTTPS://shop.example.com:8443/a@b", "HTTPS://shop.example.com:8443/a@b")]
    public void Safe_values_are_kept_without_query_and_fragment(string? input, string? expected)
    {
        Assert.True(PageUrl.TryNormalize(input, out var result));
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("http://shop.example.com")]
    [InlineData("//evil.example.com/x")]
    [InlineData("/\\evil.example.com")]
    [InlineData("checkout")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:pass@shop.example.com/")]
    [InlineData("https://user@shop.example.com/")]
    [InlineData("https://@shop.example.com/")]
    [InlineData("https://")]
    [InlineData("https:///path")]
    [InlineData("/two words")]
    [InlineData("/line\nbreak")]
    public void Unsafe_values_are_refused(string input) => Assert.False(PageUrl.TryNormalize(input, out _));

    [Fact]
    public void Length_is_measured_after_the_query_is_removed()
    {
        var longest = "/" + new string('a', ReportLimits.PageUrlMax - 1);

        Assert.True(PageUrl.TryNormalize(longest + "?" + new string('b', 900), out var kept));
        Assert.Equal(longest, kept);
        Assert.False(PageUrl.TryNormalize(longest + "a", out _));
    }
}
