using System.Net;
using System.Text;
using GetCookies.Kentico.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace GetCookies.Kentico.Tests;

public class DeclarationClientAndTagHelperTests
{
    [Fact]
    public async Task GetDeclarationHtmlAsync_RequestsExpectedEndpoint_AndCachesResponse()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<div class=\"gc-flat\">Cookies</div>", Encoding.UTF8, "text/html")
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.getcookies.co/") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesKenticoOptions
        {
            DomainId = "dom_42",
            DeclarationCacheMinutes = 30
        });

        var client = new GetCookiesKenticoClient(httpClient, cache, options);

        var first = await client.GetDeclarationHtmlAsync("nb-NO", "flat", "name,duration", false);
        var second = await client.GetDeclarationHtmlAsync("nb-NO", "flat", "name,duration", false);

        Assert.Equal("<div class=\"gc-flat\">Cookies</div>", first);
        Assert.Equal(first, second);
        Assert.Equal(1, handler.CallCount);

        var requestUri = handler.RequestedUris[0].ToString();
        Assert.Contains("api/v1/public/cookie-declaration/domains/dom_42", requestUri);
        Assert.Contains("format=html", requestUri);
        Assert.Contains("language=no", requestUri);
        Assert.Contains("layout=flat", requestUri);
        Assert.Contains("columns=name%2Cduration", requestUri);
        Assert.Contains("include_styles=false", requestUri);
    }

    [Fact]
    public async Task GetDeclarationHtmlAsync_ReturnsPaidPlanComment_OnHttp403()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.getcookies.co/") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesKenticoOptions { DomainId = "dom_free" });

        var client = new GetCookiesKenticoClient(httpClient, cache, options);
        var html = await client.GetDeclarationHtmlAsync("en", "accordion");

        Assert.Equal(
            "<!-- GetCookies.Kentico: Live Cookie Declaration requires a paid GetCookies plan (https://getcookies.co/pricing) -->",
            html);
    }

    [Fact]
    public async Task GetDeclarationAsync_DeserializesJsonDeclaration_AndCachesResult()
    {
        const string json = """
        {
          "domainId": "dom_json",
          "domain": "example.com",
          "language": "en",
          "categories": [
            {
              "id": "necessary",
              "name": "Necessary",
              "required": true,
              "cookies": [
                {
                  "name": ".AspNetCore.Antiforgery",
                  "provider": "Xperience by Kentico",
                  "duration": "Session"
                }
              ]
            }
          ]
        }
        """;

        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.getcookies.co/") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GetCookiesKenticoOptions { DomainId = "dom_json" });

        var client = new GetCookiesKenticoClient(httpClient, cache, options);

        var first = await client.GetDeclarationAsync("en");
        var second = await client.GetDeclarationAsync("en");

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal("dom_json", first!.DomainId);
        Assert.Single(first.Categories);
        Assert.Equal(".AspNetCore.Antiforgery", first.Categories[0].Cookies[0].Name);
        Assert.Contains("api/v1/public/cookie-declaration/domains/dom_json?language=en", handler.RequestedUris[0].ToString());
    }

    [Fact]
    public async Task DeclarationTagHelper_RendersEmbedModeAndServerMode()
    {
        var mockClient = Substitute.For<IGetCookiesKenticoClient>();
        mockClient.GetDeclarationHtmlAsync("en", "cards", "name,provider", true, Arg.Any<CancellationToken>())
            .Returns("<div class=\"gc-cards\">Cards HTML</div>");

        var options = Options.Create(new GetCookiesKenticoOptions
        {
            DomainId = "dom_th",
            DeclarationColumns = "name,provider"
        });

        var httpContext = new DefaultHttpContext();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        // Server mode
        var serverTagHelper = new GetCookiesDeclarationTagHelper(mockClient, options, accessor)
        {
            Language = "en",
            Layout = "cards",
            Mode = "server",
            ViewContext = new ViewContext { HttpContext = httpContext }
        };
        var (serverCtx, serverOut) = HeadTagHelperComponentTests.CreateTagHelperArgs("getcookies-declaration");
        await serverTagHelper.ProcessAsync(serverCtx, serverOut);

        Assert.Null(serverOut.TagName);
        Assert.Equal("<div class=\"gc-cards\">Cards HTML</div>", serverOut.Content.GetContent());

        // Embed mode
        var embedTagHelper = new GetCookiesDeclarationTagHelper(mockClient, options, accessor)
        {
            Language = "no",
            Layout = "flat",
            Mode = "embed",
            IncludeStyles = false,
            ViewContext = new ViewContext { HttpContext = httpContext }
        };
        var (embedCtx, embedOut) = HeadTagHelperComponentTests.CreateTagHelperArgs("getcookies-declaration");
        await embedTagHelper.ProcessAsync(embedCtx, embedOut);

        var embedHtml = embedOut.Content.GetContent();
        Assert.Contains("id=\"getcookies-declaration\"", embedHtml);
        Assert.Contains("data-domain-id=\"dom_th\"", embedHtml);
        Assert.Contains("https://api.getcookies.co/api/v1/widget/cookie-declaration.js?id=dom_th&amp;language=no&amp;layout=flat&amp;columns=name%2Cprovider&amp;include_styles=false", embedHtml);
        Assert.Contains("async></script>", embedHtml);
    }

    [Fact]
    public async Task PreferencesButtonTagHelper_RendersAccessibleButton()
    {
        var tagHelper = new GetCookiesPreferencesButtonTagHelper
        {
            Label = "Manage Cookies",
            CssClass = "btn btn-link",
            Id = "cookie-prefs-btn"
        };

        var (ctx, output) = HeadTagHelperComponentTests.CreateTagHelperArgs("getcookies-preferences-button");
        await tagHelper.ProcessAsync(ctx, output);

        Assert.Equal("button", output.TagName);
        Assert.Equal("button", output.Attributes["type"].Value);
        Assert.Equal("preferences", output.Attributes["data-getcookies-action"].Value);
        Assert.Equal("btn btn-link", output.Attributes["class"].Value);
        Assert.Equal("cookie-prefs-btn", output.Attributes["id"].Value);
        Assert.Equal("Manage Cookies", output.Content.GetContent());
    }

    [Fact]
    public void AddGetCookiesKentico_RegistersAllRequiredServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GetCookies:DomainId"] = "dom_di",
                ["GetCookies:DeclarationLayout"] = "table"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddGetCookiesKentico(configuration);

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<GetCookiesKenticoOptions>>().Value;
        var client = provider.GetRequiredService<IGetCookiesKenticoClient>();
        var components = provider.GetServices<ITagHelperComponent>().ToList();

        Assert.Equal("dom_di", options.DomainId);
        Assert.Equal("table", options.DeclarationLayout);
        Assert.NotNull(client);
        Assert.Contains(components, c => c is GetCookiesHeadTagHelperComponent);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public int CallCount { get; private set; }
        public List<Uri> RequestedUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            if (request.RequestUri is not null)
            {
                RequestedUris.Add(request.RequestUri);
            }

            return Task.FromResult(_responder(request));
        }
    }
}
