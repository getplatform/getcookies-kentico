using System.Globalization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace GetCookies.Kentico.Tests;

public class KenticoContextDetectorTests
{
    [Theory]
    [InlineData("/admin", true)]
    [InlineData("/admin/", true)]
    [InlineData("/admin/pages/edit", true)]
    [InlineData("/ADMIN/dashboard", true)]
    [InlineData("/kentico.resource/asset.js", true)]
    [InlineData("/kentico.pagebuilder/widgets", true)]
    [InlineData("/administration", false)]
    [InlineData("/administration-tips", false)]
    [InlineData("/products/admin-guide", false)]
    [InlineData("/", false)]
    public void IsKenticoAdminOrPageBuilderEdit_MatchesExactAdminSegmentAndKenticoSystemPaths(
        string path,
        bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;

        var actual = KenticoContextDetector.IsKenticoAdminOrPageBuilderEdit(context);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("?viewmode=edit", true)]
    [InlineData("?viewmode=preview", true)]
    [InlineData("?viewmode=livesite", false)]
    [InlineData("?kxp_pb_edit=1", true)]
    [InlineData("?kxp_pb_edit=0", false)]
    [InlineData("?cmspreview=1", true)]
    [InlineData("?cmspreview", true)]
    [InlineData("?cmspreview=0", false)]
    public void IsKenticoAdminOrPageBuilderEdit_DetectsQueryFlags(string queryString, bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/home";
        context.Request.QueryString = new QueryString(queryString);

        var actual = KenticoContextDetector.IsKenticoAdminOrPageBuilderEdit(context);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void IsKenticoAdminOrPageBuilderEdit_DetectsPageBuilderHttpContextItem()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/home";
        context.Items["Kentico.PageBuilder.EditMode"] = true;

        Assert.True(KenticoContextDetector.IsKenticoAdminOrPageBuilderEdit(context));
    }

    [Fact]
    public void IsKenticoAdminOrPageBuilderEdit_ReturnsFalseForNullContext()
    {
        Assert.False(KenticoContextDetector.IsKenticoAdminOrPageBuilderEdit(null));
    }

    [Theory]
    [InlineData("nb-NO", "no")]
    [InlineData("nn-NO", "no")]
    [InlineData("nb", "no")]
    [InlineData("nn", "no")]
    [InlineData("da-DK", "da")]
    [InlineData("sv-SE", "sv")]
    public void ResolveLanguage_MapsChannelCultureAndNorwegianVariantsToNo(
        string cultureName,
        string expectedLanguage)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
            var options = new GetCookiesKenticoOptions
            {
                UseChannelCultureForDeclaration = true,
                DefaultLanguage = "en"
            };

            var resolved = KenticoContextDetector.ResolveLanguage(null, options);

            Assert.Equal(expectedLanguage, resolved);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public void ResolveLanguage_PrefersExplicitLanguageAndFallsBackWhenChannelCultureDisabled()
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            var options = new GetCookiesKenticoOptions
            {
                UseChannelCultureForDeclaration = false,
                DefaultLanguage = "en"
            };

            Assert.Equal("no", KenticoContextDetector.ResolveLanguage("nn", options));
            Assert.Equal("en", KenticoContextDetector.ResolveLanguage(null, options));
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public void ResolveCspNonce_ReadsConfiguredHttpContextItemKey()
    {
        var context = new DefaultHttpContext();
        context.Items["CustomNonce"] = "  secret-nonce-42  ";
        var options = new GetCookiesKenticoOptions { CspNonceHttpContextItemKey = "CustomNonce" };

        var nonce = KenticoContextDetector.ResolveCspNonce(context, options);

        Assert.Equal("secret-nonce-42", nonce);
    }
}
