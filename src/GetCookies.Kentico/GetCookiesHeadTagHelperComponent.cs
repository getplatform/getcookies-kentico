using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace GetCookies.Kentico;

/// <summary>
/// Automatically injects the synchronous GetCookies loader script into the &lt;head&gt; element
/// on Xperience by Kentico live-site responses.
/// </summary>
public sealed class GetCookiesHeadTagHelperComponent : TagHelperComponent
{
    private readonly IOptions<GetCookiesKenticoOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public GetCookiesHeadTagHelperComponent(
        IOptions<GetCookiesKenticoOptions> options,
        IHttpContextAccessor httpContextAccessor)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    /// <summary>
    /// Ensures the GetCookies script is injected before all other scripts in &lt;head&gt;.
    /// </summary>
    public override int Order => int.MinValue;

    public override Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        if (!string.Equals(context.TagName, "head", StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        var opts = _options.Value;
        if (!opts.AutoInjectHeadScript)
        {
            return Task.CompletedTask;
        }

        var script = HeadScriptRenderer.TryRender(
            _httpContextAccessor.HttpContext,
            opts);

        if (!string.IsNullOrEmpty(script))
        {
            output.PreContent.AppendHtml(script);
            output.PreContent.AppendHtml("\n");
        }

        return Task.CompletedTask;
    }
}

internal static class HeadScriptRenderer
{
    internal static string? TryRender(
        HttpContext? httpContext,
        GetCookiesKenticoOptions options,
        string? nonceOverride = null,
        string? domainIdOverride = null)
    {
        if (options.SuppressInAdminAndPageBuilder &&
            KenticoContextDetector.IsKenticoAdminOrPageBuilderEdit(httpContext))
        {
            return null;
        }

        if (httpContext?.Items.ContainsKey(KenticoContextDetector.HeadRenderedItemKey) == true)
        {
            return null;
        }

        var nonce = string.IsNullOrWhiteSpace(nonceOverride)
            ? KenticoContextDetector.ResolveCspNonce(httpContext, options)
            : nonceOverride.Trim();

        var script = HeadScriptBuilder.Build(options, nonce, domainIdOverride);
        if (string.IsNullOrEmpty(script))
        {
            return null;
        }

        if (httpContext is not null)
        {
            httpContext.Items[KenticoContextDetector.HeadRenderedItemKey] = true;
        }

        return script;
    }
}
