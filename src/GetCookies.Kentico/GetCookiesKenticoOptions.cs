namespace GetCookies.Kentico;

/// <summary>
/// Configuration options for the GetCookies Xperience by Kentico integration.
/// </summary>
public class GetCookiesKenticoOptions
{
    /// <summary>
    /// Your GetCookies Domain ID (found in the GetCookies dashboard).
    /// </summary>
    public string DomainId { get; set; } = string.Empty;

    /// <summary>
    /// Optional GetCookies API key for authenticated endpoints.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// GetCookies Plugin API token (<c>gcpat_...</c> or <c>olc_...</c>).
    /// When set, takes precedence over <see cref="ApiKey"/> on plugin management calls.
    /// </summary>
    public string PluginToken { get; set; } = string.Empty;

    internal string ResolveApiToken()
        => !string.IsNullOrWhiteSpace(PluginToken) ? PluginToken.Trim() : ApiKey.Trim();

    /// <summary>
    /// Base URL for the GetCookies API.
    /// </summary>
    public string ApiUrl { get; set; } = "https://api.getcookies.co";

    /// <summary>
    /// URL of the synchronous GetCookies widget loader script.
    /// </summary>
    public string LoaderUrl { get; set; } = "https://api.getcookies.co/api/v1/widget/loader.js";

    /// <summary>
    /// URL of the client-side GetCookies cookie declaration embed script.
    /// </summary>
    public string DeclarationScriptUrl { get; set; } = "https://api.getcookies.co/api/v1/widget/cookie-declaration.js";

    /// <summary>
    /// Enables automatic blocking of non-essential scripts before user consent.
    /// </summary>
    public bool EnableAutoBlocking { get; set; } = true;

    /// <summary>
    /// Enables Microsoft UET Consent Mode integration in the loader script.
    /// </summary>
    public bool EnableUetConsentMode { get; set; } = true;

    /// <summary>
    /// Enables preview mode on the GetCookies loader script for testing unpublished banner configurations.
    /// </summary>
    public bool PreviewMode { get; set; }

    /// <summary>
    /// Automatically injects the synchronous GetCookies script at the top of &lt;head&gt; via a TagHelperComponent.
    /// </summary>
    public bool AutoInjectHeadScript { get; set; } = true;

    /// <summary>
    /// Suppresses banner injection on Xperience by Kentico administration routes, system paths, and Page Builder edit/preview modes.
    /// </summary>
    public bool SuppressInAdminAndPageBuilder { get; set; } = true;

    /// <summary>
    /// Resolves the cookie declaration language from the current Xperience channel UI culture when no explicit language is provided.
    /// </summary>
    public bool UseChannelCultureForDeclaration { get; set; } = true;

    /// <summary>
    /// Default ISO 639-1 language code used when channel culture resolution is disabled or unavailable.
    /// </summary>
    public string DefaultLanguage { get; set; } = "en";

    /// <summary>
    /// Default cookie declaration layout (<c>accordion</c>, <c>table</c>, <c>cards</c>, or <c>flat</c>).
    /// </summary>
    public string DeclarationLayout { get; set; } = "accordion";

    /// <summary>
    /// Comma-separated list of columns to display in the cookie declaration.
    /// </summary>
    public string DeclarationColumns { get; set; } = "name,provider,duration,description";

    /// <summary>
    /// Rendering mode for the cookie declaration (<c>server</c> or <c>embed</c>).
    /// </summary>
    public string DeclarationMode { get; set; } = "server";

    /// <summary>
    /// Includes GetCookies default declaration CSS styles when rendering the cookie declaration.
    /// </summary>
    public bool DeclarationIncludeStyles { get; set; } = true;

    /// <summary>
    /// Duration in minutes to cache server-fetched cookie declarations in <c>IMemoryCache</c>.
    /// </summary>
    public int DeclarationCacheMinutes { get; set; } = 30;

    /// <summary>
    /// Key in <c>HttpContext.Items</c> used to resolve an active Content-Security-Policy (CSP) nonce.
    /// </summary>
    public string CspNonceHttpContextItemKey { get; set; } = "CspNonce";
}
