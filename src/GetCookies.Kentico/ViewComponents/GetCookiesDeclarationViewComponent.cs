using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.Options;

namespace GetCookies.Kentico.ViewComponents;

/// <summary>
/// ViewComponent for rendering the GetCookies live cookie declaration inside Xperience by Kentico
/// Page Builder widgets and Razor views without requiring external view discovery.
/// </summary>
[ViewComponent(Name = "GetCookiesDeclaration")]
public sealed class GetCookiesDeclarationViewComponent : ViewComponent
{
    private readonly IGetCookiesKenticoClient _client;
    private readonly IOptions<GetCookiesKenticoOptions> _options;

    public GetCookiesDeclarationViewComponent(
        IGetCookiesKenticoClient client,
        IOptions<GetCookiesKenticoOptions> options)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<IViewComponentResult> InvokeAsync(
        string? language = null,
        string? layout = null,
        string? columns = null,
        string? mode = null,
        bool? includeStyles = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveToken = cancellationToken == default
            ? (HttpContext?.RequestAborted ?? CancellationToken.None)
            : cancellationToken;

        var html = await DeclarationRenderer.RenderAsync(
            _client,
            _options.Value,
            HttpContext,
            language,
            layout,
            columns,
            mode,
            includeStyles,
            effectiveToken).ConfigureAwait(false);

        return new HtmlContentViewComponentResult(new HtmlString(html));
    }
}
