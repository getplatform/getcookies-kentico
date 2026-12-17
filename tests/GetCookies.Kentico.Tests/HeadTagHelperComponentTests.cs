using System.Text.Encodings.Web;
using GetCookies.Kentico.TagHelpers;
using GetCookies.Kentico.ViewComponents;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace GetCookies.Kentico.Tests;

public class HeadTagHelperComponentTests
{
    [Fact]
    public void Order_IsIntMinValue()
    {
        var component = CreateComponent(new GetCookiesKenticoOptions { DomainId = "dom_1" }, new DefaultHttpContext());
        Assert.Equal(int.MinValue, component.Order);
    }

    [Fact]
    public async Task ProcessAsync_InjectsScriptIntoHeadPreContent_WithCspNonce()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/about";
        httpContext.Items["CspNonce"] = "nonce-999";

        var component = CreateComponent(new GetCookiesKenticoOptions { DomainId = "dom_live" }, httpContext);
        var (context, output) = CreateTagHelperArgs("head");

        await component.ProcessAsync(context, output);

        var preContent = output.PreContent.GetContent();
        Assert.Contains("https://api.getcookies.co/api/v1/widget/loader.js?id=dom_live", preContent);
        Assert.Contains("nonce=\"nonce-999\"", preContent);
        Assert.True(httpContext.Items.ContainsKey(KenticoContextDetector.HeadRenderedItemKey));
    }

    [Fact]
    public async Task ProcessAsync_SuppressesInAdminAndDeduplicatesWithHeadTagHelper()
    {
        var adminContext = new DefaultHttpContext();
        adminContext.Request.Path = "/admin/users";

        var options = Options.Create(new GetCookiesKenticoOptions
        {
            DomainId = "dom_live",
            SuppressInAdminAndPageBuilder = true
        });

        var adminComponent = CreateComponent(options.Value, adminContext);
        var (adminTagContext, adminOutput) = CreateTagHelperArgs("head");
        await adminComponent.ProcessAsync(adminTagContext, adminOutput);

        Assert.Equal(string.Empty, adminOutput.PreContent.GetContent());

        // Live request: TagHelperComponent renders once; subsequent <getcookies-head /> is suppressed
        var liveContext = new DefaultHttpContext();
        liveContext.Request.Path = "/";
        var liveAccessor = Substitute.For<IHttpContextAccessor>();
        liveAccessor.HttpContext.Returns(liveContext);

        var liveComponent = new GetCookiesHeadTagHelperComponent(options, liveAccessor);
        var (headContext, headOutput) = CreateTagHelperArgs("head");
        await liveComponent.ProcessAsync(headContext, headOutput);
        Assert.NotEmpty(headOutput.PreContent.GetContent());

        var headTagHelper = new GetCookiesHeadTagHelper(options, liveAccessor)
        {
            ViewContext = new ViewContext { HttpContext = liveContext }
        };
        var (tagContext, tagOutput) = CreateTagHelperArgs("getcookies-head");
        headTagHelper.Process(tagContext, tagOutput);

        Assert.Null(tagOutput.TagName);
        Assert.Equal(string.Empty, tagOutput.Content.GetContent());
    }

    [Fact]
    public async Task ProcessAsync_IgnoresNonHeadElements()
    {
        var httpContext = new DefaultHttpContext();
        var component = CreateComponent(new GetCookiesKenticoOptions { DomainId = "dom_live" }, httpContext);
        var (context, output) = CreateTagHelperArgs("body");

        await component.ProcessAsync(context, output);

        Assert.Equal(string.Empty, output.PreContent.GetContent());
    }

    private static GetCookiesHeadTagHelperComponent CreateComponent(
        GetCookiesKenticoOptions options,
        HttpContext httpContext)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);
        return new GetCookiesHeadTagHelperComponent(Options.Create(options), accessor);
    }

    internal static (TagHelperContext Context, TagHelperOutput Output) CreateTagHelperArgs(string tagName)
    {
        var context = new TagHelperContext(
            tagName,
            new TagHelperAttributeList(),
            new Dictionary<object, object>(),
            Guid.NewGuid().ToString("N"));

        var output = new TagHelperOutput(
            tagName,
            new TagHelperAttributeList(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        return (context, output);
    }
}

public class ViewComponentTests
{
    [Fact]
    public async Task GetCookiesDeclarationViewComponent_ReturnsServerHtmlResult()
    {
        var client = Substitute.For<IGetCookiesKenticoClient>();
        client.GetDeclarationHtmlAsync("en", "table", "name,provider,duration,description", true, Arg.Any<CancellationToken>())
            .Returns("<table class=\"gc-table\"><tr><td>_ga</td></tr></table>");

        var options = Options.Create(new GetCookiesKenticoOptions
        {
            DomainId = "dom_123",
            DeclarationMode = "server"
        });

        var component = new GetCookiesDeclarationViewComponent(client, options)
        {
            ViewComponentContext = new ViewComponentContext
            {
                ViewContext = new ViewContext { HttpContext = new DefaultHttpContext() }
            }
        };

        var result = await component.InvokeAsync(language: "en", layout: "table");

        var htmlResult = Assert.IsType<HtmlContentViewComponentResult>(result);
        using var writer = new StringWriter();
        htmlResult.EncodedContent.WriteTo(writer, HtmlEncoder.Default);

        Assert.Equal("<table class=\"gc-table\"><tr><td>_ga</td></tr></table>", writer.ToString());
    }

    [Fact]
    public async Task GetCookiesDeclarationViewComponent_SupportsEmbedModeWithCspNonce()
    {
        var client = Substitute.For<IGetCookiesKenticoClient>();
        var options = Options.Create(new GetCookiesKenticoOptions
        {
            DomainId = "dom_embed",
            DeclarationMode = "server"
        });

        var httpContext = new DefaultHttpContext();
        httpContext.Items["CspNonce"] = "vc-nonce";

        var component = new GetCookiesDeclarationViewComponent(client, options)
        {
            ViewComponentContext = new ViewComponentContext
            {
                ViewContext = new ViewContext { HttpContext = httpContext }
            }
        };

        var result = await component.InvokeAsync(language: "no", layout: "flat", mode: "embed");

        var htmlResult = Assert.IsType<HtmlContentViewComponentResult>(result);
        using var writer = new StringWriter();
        htmlResult.EncodedContent.WriteTo(writer, HtmlEncoder.Default);
        var html = writer.ToString();

        Assert.Contains("id=\"getcookies-declaration\"", html);
        Assert.Contains("data-getcookies-declaration", html);
        Assert.Contains("id=\"GetCookiesDeclaration\"", html);
        Assert.Contains("language=no", html);
        Assert.Contains("layout=flat", html);
        Assert.Contains("nonce=\"vc-nonce\"", html);
        Assert.Contains(" async></script>", html);
        await client.DidNotReceiveWithAnyArgs().GetDeclarationHtmlAsync();
    }
}
