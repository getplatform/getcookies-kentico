using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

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

    Task<GetCookiesPluginStatus?> GetPluginStatusAsync(
        string? language = null,
        CancellationToken cancellationToken = default);

    Task<GetCookiesMatchStyleResult> MatchSiteStyleAsync(
        string? siteUrl = null,
        bool apply = true,
        string paletteSource = "page",
        CancellationToken cancellationToken = default);

    Task<GetCookiesAppearanceUpdateResult> UpdateAppearanceAsync(
        GetCookiesAppearanceUpdate request,
        CancellationToken cancellationToken = default);

    Task<GetCookiesDeclarationSettingsResult> UpdateDeclarationSettingsAsync(
        GetCookiesDeclarationSettingsUpdate request,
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
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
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
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _cacheTokens = new(StringComparer.OrdinalIgnoreCase);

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
                CacheValue(cacheKey, PaidPlanRequiredComment, Math.Min(opts.DeclarationCacheMinutes, 5), domainId);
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
            CacheValue(cacheKey, html, opts.DeclarationCacheMinutes, domainId);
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
                CacheValue(cacheKey, declaration, opts.DeclarationCacheMinutes, domainId);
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

    public async Task<GetCookiesPluginStatus?> GetPluginStatusAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return null;
        }

        var domainId = opts.DomainId.Trim();
        var lang = KenticoContextDetector.ResolveLanguage(language, opts);
        var relativePath = $"api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/status?language={Uri.EscapeDataString(lang)}";

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Get, relativePath, opts);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                _logger?.LogWarning("GetCookies plugin status request failed with status {StatusCode}.", (int)response.StatusCode);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<GetCookiesPluginStatus>(JsonOptions, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error fetching GetCookies plugin status for domain {DomainId}.", domainId);
            return null;
        }
    }

    public async Task<GetCookiesMatchStyleResult> MatchSiteStyleAsync(
        string? siteUrl = null,
        bool apply = true,
        string paletteSource = "page",
        CancellationToken cancellationToken = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return new GetCookiesMatchStyleResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var domainId = opts.DomainId.Trim();
        var relativePath = $"api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/match-style";
        var payload = new
        {
            url = string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.Trim(),
            palette_source = string.Equals(paletteSource, "logo", StringComparison.OrdinalIgnoreCase) ? "logo" : "page",
            apply
        };

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Post, relativePath, opts, payload);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new GetCookiesMatchStyleResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = await ReadErrorDetailAsync(response, cancellationToken).ConfigureAwait(false)
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<GetCookiesMatchStyleResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
            return (parsed ?? new GetCookiesMatchStyleResult()) with { Success = true, StatusCode = (int)response.StatusCode };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error matching site style for domain {DomainId}.", domainId);
            return new GetCookiesMatchStyleResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    public async Task<GetCookiesAppearanceUpdateResult> UpdateAppearanceAsync(
        GetCookiesAppearanceUpdate requestBody,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestBody);

        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return new GetCookiesAppearanceUpdateResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var domainId = opts.DomainId.Trim();
        var relativePath = $"api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/appearance";

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Patch, relativePath, opts, requestBody);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new GetCookiesAppearanceUpdateResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = await ReadErrorDetailAsync(response, cancellationToken).ConfigureAwait(false)
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<GetCookiesAppearanceUpdateResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
            return (parsed ?? new GetCookiesAppearanceUpdateResult()) with { Success = true, StatusCode = (int)response.StatusCode };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error updating banner appearance for domain {DomainId}.", domainId);
            return new GetCookiesAppearanceUpdateResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    public async Task<GetCookiesDeclarationSettingsResult> UpdateDeclarationSettingsAsync(
        GetCookiesDeclarationSettingsUpdate requestBody,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestBody);

        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.DomainId))
        {
            return new GetCookiesDeclarationSettingsResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var domainId = opts.DomainId.Trim();
        var relativePath = $"api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/declaration";

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Put, relativePath, opts, requestBody);
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new GetCookiesDeclarationSettingsResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = await ReadErrorDetailAsync(response, cancellationToken).ConfigureAwait(false)
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<GetCookiesDeclarationSettingsResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
            InvalidateDomainCache(domainId);
            return (parsed ?? new GetCookiesDeclarationSettingsResult()) with { Success = true, StatusCode = (int)response.StatusCode };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error updating declaration settings for domain {DomainId}.", domainId);
            return new GetCookiesDeclarationSettingsResult { Success = false, StatusCode = 502, Error = ex.Message };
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
        var token = opts.ResolveApiToken();
        if (!string.IsNullOrWhiteSpace(token) &&
            _httpClient.DefaultRequestHeaders.Authorization is null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private HttpRequestMessage CreatePluginRequest(
        HttpMethod method,
        string relativePath,
        GetCookiesKenticoOptions opts,
        object? jsonBody = null)
    {
        var requestUri = _httpClient.BaseAddress is not null
            ? new Uri(relativePath, UriKind.Relative)
            : new Uri($"{(string.IsNullOrWhiteSpace(opts.ApiUrl) ? "https://api.getcookies.co" : opts.ApiUrl.TrimEnd('/'))}/{relativePath}", UriKind.Absolute);

        var request = new HttpRequestMessage(method, requestUri);
        var token = opts.ResolveApiToken();
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("X-API-Key", token);
        }

        if (jsonBody is not null)
        {
            var json = JsonSerializer.Serialize(jsonBody, JsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static async Task<string> ReadErrorDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                {
                    return detail.GetString() ?? $"HTTP {(int)response.StatusCode}";
                }
            }
        }
        catch
        {
            // Ignore malformed error body
        }

        return $"Request failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).";
    }

    private void CacheValue<T>(string key, T value, int minutes, string? domainId = null)
    {
        if (minutes <= 0)
        {
            return;
        }

        var entryOptions = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(minutes)
        };
        if (!string.IsNullOrWhiteSpace(domainId))
        {
            entryOptions.AddExpirationToken(GetCacheToken(domainId));
        }

        _cache.Set(key, value, entryOptions);
    }

    private IChangeToken GetCacheToken(string domainId)
    {
        var key = domainId.Trim().ToLowerInvariant();
        var cts = _cacheTokens.GetOrAdd(key, _ => new CancellationTokenSource());
        if (cts.IsCancellationRequested)
        {
            var fresh = new CancellationTokenSource();
            if (_cacheTokens.TryUpdate(key, fresh, cts))
            {
                cts.Dispose();
                cts = fresh;
            }
            else
            {
                fresh.Dispose();
                cts = _cacheTokens.GetOrAdd(key, _ => new CancellationTokenSource());
            }
        }
        return new CancellationChangeToken(cts.Token);
    }

    private void InvalidateDomainCache(string domainId)
    {
        var key = domainId.Trim().ToLowerInvariant();
        if (_cacheTokens.TryRemove(key, out var cts))
        {
            try
            {
                cts.Cancel();
            }
            finally
            {
                cts.Dispose();
            }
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
