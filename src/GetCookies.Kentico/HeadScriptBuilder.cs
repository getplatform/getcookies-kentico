using System.Net;
using System.Text;

namespace GetCookies.Kentico;

/// <summary>
/// Builds the synchronous GetCookies consent loader &lt;script&gt; tag for Xperience by Kentico.
/// </summary>
public static class HeadScriptBuilder
{
    private const string DefaultLoaderUrl = "https://api.getcookies.co/api/v1/widget/loader.js";

    /// <summary>
    /// Builds the synchronous &lt;script&gt; tag for the given options and optional domain/CSP nonce overrides.
    /// Returns an empty string when <c>DomainId</c> is not configured.
    /// </summary>
    public static string Build(
        GetCookiesKenticoOptions options,
        string? cspNonce = null,
        string? domainIdOverride = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        var domainId = string.IsNullOrWhiteSpace(domainIdOverride)
            ? options.DomainId
            : domainIdOverride.Trim();

        if (string.IsNullOrWhiteSpace(domainId))
        {
            return string.Empty;
        }

        var loaderUrl = string.IsNullOrWhiteSpace(options.LoaderUrl)
            ? DefaultLoaderUrl
            : options.LoaderUrl.Trim().TrimEnd('?');

        var separator = loaderUrl.Contains('?') ? "&" : "?";
        var src = $"{loaderUrl}{separator}id={Uri.EscapeDataString(domainId.Trim())}";

        var sb = new StringBuilder();
        sb.Append("<script src=\"");
        sb.Append(WebUtility.HtmlEncode(src));
        sb.Append("\" data-platform=\"kentico\" data-cfasync=\"false\" data-no-optimize=\"1\" data-no-defer=\"1\"");

        if (options.EnableAutoBlocking)
        {
            sb.Append(" data-blocking=\"true\"");
        }

        if (options.EnableUetConsentMode)
        {
            sb.Append(" data-uet-consent=\"true\"");
        }

        if (options.PreviewMode)
        {
            sb.Append(" data-preview=\"true\"");
        }

        if (!string.IsNullOrWhiteSpace(cspNonce))
        {
            sb.Append(" nonce=\"");
            sb.Append(WebUtility.HtmlEncode(cspNonce.Trim()));
            sb.Append('"');
        }

        sb.Append("></script>");
        return sb.ToString();
    }
}
