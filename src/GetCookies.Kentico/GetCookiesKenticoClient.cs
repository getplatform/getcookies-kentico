using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GetCookies.Kentico;

/// <summary>
/// Client for retrieving live cookie declarations from the GetCookies public API.
/// </summary>
public interface IGetCookiesKenticoClient
{
    /// <summary>
    /// Fetches the rendered HTML cookie declaration for the configured domain.
    /// </summary>
    Task<string> GetDeclarationHtmlAsync(
        string? language = null,
        string? layout = null,
        string? columns = null,
        bool? includeStyles = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches the structured JSON cookie declaration for the configured domain.
    /// </summary>
    Task<CookieDeclaration?> GetDeclarationAsync(
        string? language = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Default HTTP-based implementation of <see cref="IGetCookiesKenticoClient"/> with <see cref="IMemoryCache"/> caching.
/// </summary>
public sealed class GetCookiesKenticoClient : IGetCookiesKenticoClient
{
    internal const string PaidPlanRequiredComment =
        "<!-- GetCookies.Kentico: Live Cookie Declaration requires a paid GetCookies plan (https://getcookies.co/pricing) -->";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> ValidLayouts = new(StringComparer.OrdinalIgnoreCase)
    {
        "accordion",
        "table",
        "cards",
        "flat"
    };

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly IOptions<GetCookiesKenticoOptions> _options;
    private readonly ILogger<GetCookiesKenticoClient>? _logger;

    public GetCookiesKenticoClient(
        HttpClient httpClient,
        IMemoryCache cache,
        IOptions<GetCookiesKenticoOptions> options,
        ILogger<GetCookiesKenticoClient>? logger = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger;
    }

    public async Task<string> GetDeclarationHtmlAsync(
        string? language = null,
        string? layout = null,
        string? columns = null,
        bool? includeStyles = null,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return "<!-- GetCookies.Kentico: DomainId is not configured -->";
        }

        var domainId = opts.DomainId.Trim();
        var resolvedLang = KenticoContextDetector.ResolveLanguage(language, opts);
        var resolvedLayout = NormalizeLayout(layout, opts.DeclarationLayout);
        var resolvedColumns = string.IsNullOrWhiteSpace(columns)
            ? opts.DeclarationColumns
            : columns.Trim();
        var resolvedIncludeStyles = includeStyles ?? opts.DeclarationIncludeStyles;

        var cacheKey = $"getcookies:kentico:decl:html:{domainId}:{resolvedLang}:{resolvedLayout}:{resolvedColumns}:{resolvedIncludeStyles}";
        if (opts.DeclarationCacheMinutes > 0 &&
            _cache.TryGetValue(cacheKey, out string? cachedHtml) &&
            cachedHtml is not null)
        {
            return cachedHtml;
        }

        var relativePath =
            $"api/v1/public/cookie-declaration/domains/{Uri.EscapeDataString(domainId)}" +
            $"?format=html&language={Uri.EscapeDataString(resolvedLang)}" +
            $"&layout={Uri.EscapeDataString(resolvedLayout)}" +
            $"&columns={Uri.EscapeDataString(resolvedColumns)}" +
            $"&include_styles={(resolvedIncludeStyles ? "true" : "false")}";

        try
        {
            using var request = CreateRequest(relativePath, opts);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                CacheValue(cacheKey, PaidPlanRequiredComment, Math.Min(opts.DeclarationCacheMinutes, 5));
                return PaidPlanRequiredComment;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger?.LogWarning(
                    "GetCookies cookie declaration HTML request failed with status {StatusCode} for domain {DomainId}.",
                    (int)response.StatusCode,
                    domainId);
                return $"<!-- GetCookies.Kentico: Failed to load cookie declaration (HTTP {(int)response.StatusCode}) -->";
            }

            var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            CacheValue(cacheKey, html, opts.DeclarationCacheMinutes);
            return html;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GetCookies cookie declaration HTML request failed for domain {DomainId}.", domainId);
            return "<!-- GetCookies.Kentico: Cookie declaration temporarily unavailable -->";
        }
    }

    public async Task<CookieDeclaration?> GetDeclarationAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return null;
        }

        var domainId = opts.DomainId.Trim();
        var resolvedLang = KenticoContextDetector.ResolveLanguage(language, opts);
        var cacheKey = $"getcookies:kentico:decl:json:{domainId}:{resolvedLang}";

        if (opts.DeclarationCacheMinutes > 0 &&
            _cache.TryGetValue(cacheKey, out CookieDeclaration? cachedDeclaration) &&
            cachedDeclaration is not null)
        {
            return cachedDeclaration;
        }

        var relativePath =
            $"api/v1/public/cookie-declaration/domains/{Uri.EscapeDataString(domainId)}" +
            $"?language={Uri.EscapeDataString(resolvedLang)}";

        try
        {
            using var request = CreateRequest(relativePath, opts);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.Forbidden || !response.IsSuccessStatusCode)
            {
                _logger?.LogWarning(
                    "GetCookies cookie declaration JSON request failed with status {StatusCode} for domain {DomainId}.",
                    (int)response.StatusCode,
                    domainId);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var declaration = JsonSerializer.Deserialize<CookieDeclaration>(json, JsonOptions);
            if (declaration is not null)
            {
                CacheValue(cacheKey, declaration, opts.DeclarationCacheMinutes);
            }

            return declaration;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GetCookies cookie declaration JSON request failed for domain {DomainId}.", domainId);
            return null;
        }
    }

    internal static string NormalizeLayout(string? layout, string? fallbackLayout)
    {
        if (!string.IsNullOrWhiteSpace(layout))
        {
            var trimmed = layout.Trim().ToLowerInvariant();
            if (ValidLayouts.Contains(trimmed))
            {
                return trimmed;
            }
        }

        if (!string.IsNullOrWhiteSpace(fallbackLayout))
        {
            var trimmedFallback = fallbackLayout.Trim().ToLowerInvariant();
            if (ValidLayouts.Contains(trimmedFallback))
            {
                return trimmedFallback;
            }
        }

        return "accordion";
    }

    private HttpRequestMessage CreateRequest(string relativePath, GetCookiesKenticoOptions opts)
    {
        var requestUri = _httpClient.BaseAddress is not null
            ? new Uri(relativePath, UriKind.Relative)
            : new Uri($"{(string.IsNullOrWhiteSpace(opts.ApiUrl) ? "https://api.getcookies.co" : opts.ApiUrl.TrimEnd('/'))}/{relativePath}", UriKind.Absolute);

        var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        if (!string.IsNullOrWhiteSpace(opts.ApiKey) &&
            _httpClient.DefaultRequestHeaders.Authorization is null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.ApiKey.Trim());
        }

        return request;
    }

    private void CacheValue<T>(string key, T value, int minutes)
    {
        if (minutes > 0)
        {
            _cache.Set(key, value, TimeSpan.FromMinutes(minutes));
        }
    }
}

internal static class DeclarationRenderer
{
    private const string DefaultDeclarationScriptUrl = "https://api.getcookies.co/api/v1/widget/cookie-declaration.js";

    internal static async Task<string> RenderAsync(
        IGetCookiesKenticoClient client,
        GetCookiesKenticoOptions options,
        HttpContext? httpContext,
        string? language,
        string? layout,
        string? columns,
        string? mode,
        bool? includeStyles,
        CancellationToken cancellationToken)
    {
        var effectiveMode = string.IsNullOrWhiteSpace(mode)
            ? options.DeclarationMode
            : mode.Trim();

        var resolvedLanguage = KenticoContextDetector.ResolveLanguage(language, options);
        var resolvedLayout = GetCookiesKenticoClient.NormalizeLayout(layout, options.DeclarationLayout);
        var resolvedColumns = string.IsNullOrWhiteSpace(columns)
            ? options.DeclarationColumns
            : columns.Trim();
        var resolvedIncludeStyles = includeStyles ?? options.DeclarationIncludeStyles;

        if (effectiveMode.Equals("embed", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(options.DomainId))
            {
                return "<!-- GetCookies.Kentico: DomainId is not configured -->";
            }

            var domainId = options.DomainId.Trim();
            var scriptUrl = string.IsNullOrWhiteSpace(options.DeclarationScriptUrl)
                ? DefaultDeclarationScriptUrl
                : options.DeclarationScriptUrl.Trim().TrimEnd('?');
            var separator = scriptUrl.Contains('?') ? "&" : "?";
            var includeStylesStr = resolvedIncludeStyles ? "true" : "false";
            var src =
                $"{scriptUrl}{separator}id={Uri.EscapeDataString(domainId)}" +
                $"&language={Uri.EscapeDataString(resolvedLanguage)}" +
                $"&layout={Uri.EscapeDataString(resolvedLayout)}" +
                $"&columns={Uri.EscapeDataString(resolvedColumns)}" +
                $"&include_styles={includeStylesStr}";

            var nonce = KenticoContextDetector.ResolveCspNonce(httpContext, options);
            var sb = new StringBuilder();
            sb.Append("<div id=\"getcookies-declaration\" data-getcookies-declaration data-domain-id=\"");
            sb.Append(WebUtility.HtmlEncode(domainId));
            sb.Append("\" data-language=\"");
            sb.Append(WebUtility.HtmlEncode(resolvedLanguage));
            sb.Append("\" data-layout=\"");
            sb.Append(WebUtility.HtmlEncode(resolvedLayout));
            sb.Append("\" data-columns=\"");
            sb.Append(WebUtility.HtmlEncode(resolvedColumns));
            sb.Append("\"></div>");
            sb.Append("<script id=\"GetCookiesDeclaration\" src=\"");
            sb.Append(WebUtility.HtmlEncode(src));
            sb.Append("\" data-id=\"");
            sb.Append(WebUtility.HtmlEncode(domainId));
            sb.Append("\" data-language=\"");
            sb.Append(WebUtility.HtmlEncode(resolvedLanguage));
            sb.Append("\" data-layout=\"");
            sb.Append(WebUtility.HtmlEncode(resolvedLayout));
            sb.Append("\" data-columns=\"");
            sb.Append(WebUtility.HtmlEncode(resolvedColumns));
            sb.Append("\" data-include-styles=\"");
            sb.Append(includeStylesStr);
            sb.Append('"');

            if (!string.IsNullOrWhiteSpace(nonce))
            {
                sb.Append(" nonce=\"");
                sb.Append(WebUtility.HtmlEncode(nonce));
                sb.Append('"');
            }

            sb.Append(" async></script>");
            return sb.ToString();
        }

        return await client.GetDeclarationHtmlAsync(
            resolvedLanguage,
            resolvedLayout,
            resolvedColumns,
            resolvedIncludeStyles,
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Structured representation of a GetCookies cookie declaration returned by the JSON API.
/// </summary>
public sealed class CookieDeclaration
{
    public string DomainId { get; set; } = string.Empty;
    public string? Domain { get; set; }
    public string Language { get; set; } = "en";
    public DateTimeOffset? UpdatedAt { get; set; }
    public List<CookieDeclarationCategory> Categories { get; set; } = [];
}

/// <summary>
/// Cookie category group within a <see cref="CookieDeclaration"/>.
/// </summary>
public sealed class CookieDeclarationCategory
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Required { get; set; }
    public List<CookieDeclarationItem> Cookies { get; set; } = [];
}

/// <summary>
/// Individual cookie entry within a <see cref="CookieDeclarationCategory"/>.
/// </summary>
public sealed class CookieDeclarationItem
{
    public string Name { get; set; } = string.Empty;
    public string? Provider { get; set; }
    public string? Purpose { get; set; }
    public string? Description { get; set; }
    public string? Duration { get; set; }
    public string? Type { get; set; }
}
