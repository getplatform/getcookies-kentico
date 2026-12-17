using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace GetCookies.Kentico.TagHelpers;

/// <summary>
/// Renders the GetCookies live cookie declaration (&lt;getcookies-declaration /&gt;) via server-side HTML
/// or client-side embed script.
/// </summary>
[HtmlTargetElement("getcookies-declaration")]
public sealed class GetCookiesDeclarationTagHelper : TagHelper
{
    private readonly IGetCookiesKenticoClient _client;
    private readonly IOptions<GetCookiesKenticoOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public GetCookiesDeclarationTagHelper(
        IGetCookiesKenticoClient client,
        IOptions<GetCookiesKenticoOptions> options,
        IHttpContextAccessor httpContextAccessor)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    [HtmlAttributeName("language")]
    public string? Language { get; set; }

    [HtmlAttributeName("layout")]
    public string? Layout { get; set; }

    [HtmlAttributeName("columns")]
    public string? Columns { get; set; }

    [HtmlAttributeName("mode")]
    public string? Mode { get; set; }

    [HtmlAttributeName("include-styles")]
    public bool? IncludeStyles { get; set; }

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext? ViewContext { get; set; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        var httpContext = ViewContext?.HttpContext ?? _httpContextAccessor.HttpContext;
        var html = await DeclarationRenderer.RenderAsync(
            _client,
            _options.Value,
            httpContext,
            Language,
            Layout,
            Columns,
            Mode,
            IncludeStyles,
            httpContext?.RequestAborted ?? CancellationToken.None).ConfigureAwait(false);

        output.TagName = null;
        output.Content.SetHtmlContent(html);
    }
}
