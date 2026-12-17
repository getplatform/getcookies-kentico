using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace GetCookies.Kentico.TagHelpers;

/// <summary>
/// Explicitly renders the synchronous GetCookies consent loader script (&lt;getcookies-head /&gt;).
/// Automatically deduplicates if <see cref="GetCookiesHeadTagHelperComponent"/> has already rendered it.
/// </summary>
[HtmlTargetElement("getcookies-head")]
public sealed class GetCookiesHeadTagHelper : TagHelper
{
    private readonly IOptions<GetCookiesKenticoOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public GetCookiesHeadTagHelper(
        IOptions<GetCookiesKenticoOptions> options,
        IHttpContextAccessor httpContextAccessor)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    /// <summary>
    /// Optional domain ID override for multi-channel Xperience by Kentico sites.
    /// </summary>
    [HtmlAttributeName("domain-id")]
    public string? DomainId { get; set; }

    /// <summary>
    /// Optional CSP nonce override.
    /// </summary>
    [HtmlAttributeName("nonce")]
    public string? Nonce { get; set; }

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext? ViewContext { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        var httpContext = ViewContext?.HttpContext ?? _httpContextAccessor.HttpContext;
        var script = HeadScriptRenderer.TryRender(
            httpContext,
            _options.Value,
            Nonce,
            DomainId);

        if (string.IsNullOrEmpty(script))
        {
            output.SuppressOutput();
            return;
        }

        output.TagName = null;
        output.Content.SetHtmlContent(script);
    }
}
