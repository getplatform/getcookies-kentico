using System.Net;
using System.Text;
using GetCookies.Kentico.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace GetCookies.Kentico.Tests;

public class AdminStudioAndPluginClientTests
{
    private const string SampleDomainId = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";
    private const string SampleToken = "gcpat_kentico_token_123";

    [Fact]
    public async Task PluginClient_Methods_CallExpectedEndpoints_AndInvalidateCache()
    {
        var htmlCalls = 0;
        var handler = new RecordingHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (req.Method == HttpMethod.Get && path.Contains("/public/cookie-declaration/"))
            {
                htmlCalls++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"<div>kentico-decl-{htmlCalls}</div>", Encoding.UTF8, "text/html")
                };
            }

            if (req.Method == HttpMethod.Get && path.EndsWith("/status"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                    {
                      "domain_id": "1b4e28ba-2fa1-11d2-883f-0016d3cca427",
                      "authenticated": true,
                      "paid_mode": true,
                      "plan_tier": "starter",
                      "appearance": { "primary_color": "#2563eb", "border_radius": 8 },
                      "declaration": { "layout": "flat", "cookies": [ { "name": "_ga", "visibility_key": "_ga|.example.com", "visible": true } ] }
                    }
                    """, Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Post && path.EndsWith("/match-style"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"applied":true,"palette_source":"page","appearance":{"primary_color":"#0f766e"}}""", Encoding.UTF8, "application/json")
                };
            }

            if (req.Method == HttpMethod.Patch && path.EndsWith("/appearance"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"updated":true,"appearance":{"layout":"banner","border_radius":12}}""", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"updated":true,"total_detected_cookies":3,"visible_cookies_count":2,"hidden_cookies_count":1,"cookies":[]}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.getcookies.co/") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesKenticoOptions
        {
            DomainId = SampleDomainId,
            PluginToken = SampleToken,
            UseChannelCultureForDeclaration = false
        });
        var client = new GetCookiesKenticoClient(http, cache, options);

        var status = await client.GetPluginStatusAsync("en");
        Assert.NotNull(status);
        Assert.True(status!.PaidMode);
        Assert.Equal($"Bearer {SampleToken}", handler.LastAuthorization);
        Assert.Equal(SampleToken, handler.LastApiKey);

        var match = await client.MatchSiteStyleAsync("https://example.com/", true, "page");
        Assert.True(match.Success);
        Assert.Equal("#0f766e", match.Appearance?.PrimaryColor);

        var app = await client.UpdateAppearanceAsync(new GetCookiesAppearanceUpdate { Layout = "banner", BorderRadius = 12 });
        Assert.True(app.Success);
        Assert.Equal("banner", app.Appearance?.Layout);

        Assert.Equal("<div>kentico-decl-1</div>", await client.GetDeclarationHtmlAsync());
        Assert.Equal("<div>kentico-decl-1</div>", await client.GetDeclarationHtmlAsync());
        Assert.Equal(1, htmlCalls);

        var decl = await client.UpdateDeclarationSettingsAsync(new GetCookiesDeclarationSettingsUpdate
        {
            Enabled = true,
            Layout = "flat",
            HiddenCookies = ["_fbp|.example.com"]
        });
        Assert.True(decl.Success);
        Assert.Equal(2, decl.VisibleCookiesCount);

        Assert.Equal("<div>kentico-decl-2</div>", await client.GetDeclarationHtmlAsync());
        Assert.Equal(2, htmlCalls);
    }

    [Fact]
    public async Task AdminStudioTagHelper_RendersPaidAndFreeModes()
    {
        var client = Substitute.For<IGetCookiesKenticoClient>();
        client.GetPluginStatusAsync("en", Arg.Any<CancellationToken>())
            .Returns(
                new GetCookiesPluginStatus
                {
                    DomainId = SampleDomainId,
                    PaidMode = true,
                    PlanTier = "pro",
                    Declaration = new GetCookiesDeclarationDetails
                    {
                        Cookies = [new GetCookiesDetectedCookie { Name = "_ga", VisibilityKey = "_ga|.example.com", Visible = true }]
                    }
                },
                new GetCookiesPluginStatus
                {
                    DomainId = SampleDomainId,
                    PaidMode = false,
                    PlanTier = "free",
                    Urls = new GetCookiesPluginUrls { Upgrade = $"https://getcookies.co/billing?domain={SampleDomainId}" }
                });

        var options = Options.Create(new GetCookiesKenticoOptions
        {
            DomainId = SampleDomainId,
            PluginToken = SampleToken,
            UseChannelCultureForDeclaration = false
        });
        var httpContext = new DefaultHttpContext();
        httpContext.Items["CspNonce"] = "kentico-nonce";
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var tagHelper = new GetCookiesAdminStudioTagHelper(client, options, accessor)
        {
            ViewContext = new ViewContext { HttpContext = httpContext }
        };

        var (ctx1, paidOut) = HeadTagHelperComponentTests.CreateTagHelperArgs("getcookies-admin-studio");
        await tagHelper.ProcessAsync(ctx1, paidOut);
        var paidHtml = paidOut.Content.GetContent();
        Assert.Contains("data-paid-mode=\"true\"", paidHtml);
        Assert.Contains("Paid Mode Active (pro)", paidHtml);
        Assert.Contains("Match My Site's Design", paidHtml);
        Assert.Contains("Showing 1 of 1 detected cookies", paidHtml);
        Assert.Contains("nonce=\"kentico-nonce\"", paidHtml);

        var (ctx2, freeOut) = HeadTagHelperComponentTests.CreateTagHelperArgs("getcookies-admin-studio");
        await tagHelper.ProcessAsync(ctx2, freeOut);
        var freeHtml = freeOut.Content.GetContent();
        Assert.Contains("data-paid-mode=\"false\"", freeHtml);
        Assert.Contains("Paid Mode Preview (Starter+)", freeHtml);
        Assert.Contains("Activate Paid Mode on GetCookies.co", freeHtml);
    }

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public string? LastAuthorization { get; private set; }
        public string? LastApiKey { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastApiKey = request.Headers.TryGetValues("X-API-Key", out var v) ? v.FirstOrDefault() : null;
            return Task.FromResult(responder(request));
        }
    }
}
