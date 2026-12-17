using Xunit;

namespace GetCookies.Kentico.Tests;

public class HeadScriptBuilderTests
{
    [Fact]
    public void Build_ReturnsEmptyString_WhenDomainIdIsMissing()
    {
        var options = new GetCookiesKenticoOptions { DomainId = "  " };

        var html = HeadScriptBuilder.Build(options);

        Assert.Equal(string.Empty, html);
    }

    [Fact]
    public void Build_GeneratesSynchronousScriptWithKenticoAttributes()
    {
        var options = new GetCookiesKenticoOptions
        {
            DomainId = "dom_abc123",
            EnableAutoBlocking = true,
            EnableUetConsentMode = true,
            PreviewMode = false
        };

        var html = HeadScriptBuilder.Build(options);

        Assert.StartsWith("<script ", html);
        Assert.EndsWith("></script>", html);
        Assert.Contains("src=\"https://api.getcookies.co/api/v1/widget/loader.js?id=dom_abc123\"", html);
        Assert.Contains("data-platform=\"kentico\"", html);
        Assert.Contains("data-cfasync=\"false\"", html);
        Assert.Contains("data-no-optimize=\"1\"", html);
        Assert.Contains("data-no-defer=\"1\"", html);
        Assert.Contains("data-blocking=\"true\"", html);
        Assert.Contains("data-uet-consent=\"true\"", html);
        Assert.DoesNotContain("data-preview=", html);
        Assert.DoesNotContain(" async", html);
        Assert.DoesNotContain(" defer", html);
    }

    [Fact]
    public void Build_OmitsDisabledFlags_AndIncludesPreviewAndNonceWhenProvided()
    {
        var options = new GetCookiesKenticoOptions
        {
            DomainId = "dom_xyz",
            EnableAutoBlocking = false,
            EnableUetConsentMode = false,
            PreviewMode = true
        };

        var html = HeadScriptBuilder.Build(options, cspNonce: "nonce-value-123");

        Assert.DoesNotContain("data-blocking=", html);
        Assert.DoesNotContain("data-uet-consent=", html);
        Assert.Contains("data-preview=\"true\"", html);
        Assert.Contains("nonce=\"nonce-value-123\"", html);
        Assert.DoesNotContain(" async", html);
        Assert.DoesNotContain(" defer", html);
    }

    [Fact]
    public void Build_EscapesDomainIdAndHtmlEncodesNonce()
    {
        var options = new GetCookiesKenticoOptions
        {
            DomainId = "dom default",
            LoaderUrl = "https://cdn.example.com/loader.js"
        };

        var html = HeadScriptBuilder.Build(
            options,
            cspNonce: "abc\"<>",
            domainIdOverride: "override id/1");

        Assert.Contains("src=\"https://cdn.example.com/loader.js?id=override%20id%2F1\"", html);
        Assert.Contains("nonce=\"abc&quot;&lt;&gt;\"", html);
    }
}
