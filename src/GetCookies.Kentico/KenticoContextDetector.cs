using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace GetCookies.Kentico;

/// <summary>
/// Inspects the current Xperience by Kentico HTTP request context for administration/Page Builder state,
/// channel culture language resolution, and CSP nonces.
/// </summary>
public static class KenticoContextDetector
{
    internal const string PageBuilderEditModeItemKey = "Kentico.PageBuilder.EditMode";
    internal const string HeadRenderedItemKey = "GetCookies.Kentico.HeadRendered";

    /// <summary>
    /// Returns <c>true</c> if the current request targets Xperience by Kentico administration routes,
    /// internal Kentico system endpoints, or Page Builder edit/preview mode.
    /// </summary>
    public static bool IsKenticoAdminOrPageBuilderEdit(HttpContext? context)
    {
        if (context is null)
        {
            return false;
        }

        if (context.Items.TryGetValue(PageBuilderEditModeItemKey, out var editModeValue))
        {
            if (editModeValue is true ||
                (editModeValue is string editModeStr && editModeStr.Equals("true", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        var path = context.Request.Path.Value;
        if (!string.IsNullOrEmpty(path))
        {
            if (path.Equals("/admin", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/admin/", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/kentico.", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var query = context.Request.Query;
        if (query.Count > 0)
        {
            if (query.TryGetValue("viewmode", out var viewModeValues) &&
                ContainsAnyIgnoreCase(viewModeValues, "edit", "preview"))
            {
                return true;
            }

            if (query.TryGetValue("kxp_pb_edit", out var kxpEditValues) &&
                IsTruthy(kxpEditValues))
            {
                return true;
            }

            if (query.TryGetValue("cmspreview", out var cmsPreviewValues) &&
                IsTruthyOrFlag(cmsPreviewValues))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves the ISO 639-1 language code for the cookie declaration, mapping Norwegian <c>nb</c>/<c>nn</c> to <c>no</c>.
    /// </summary>
    public static string ResolveLanguage(string? explicitLanguage, GetCookiesKenticoOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.IsNullOrWhiteSpace(explicitLanguage))
        {
            return NormalizeLanguageCode(explicitLanguage);
        }

        if (options.UseChannelCultureForDeclaration)
        {
            var uiLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (!string.IsNullOrWhiteSpace(uiLanguage) &&
                !uiLanguage.Equals("iv", StringComparison.OrdinalIgnoreCase))
            {
                return NormalizeLanguageCode(uiLanguage);
            }
        }

        return string.IsNullOrWhiteSpace(options.DefaultLanguage)
            ? "en"
            : NormalizeLanguageCode(options.DefaultLanguage);
    }

    /// <summary>
    /// Resolves a CSP nonce from <see cref="HttpContext.Items"/> using <see cref="GetCookiesKenticoOptions.CspNonceHttpContextItemKey"/>.
    /// </summary>
    public static string? ResolveCspNonce(HttpContext? context, GetCookiesKenticoOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (context is null || string.IsNullOrWhiteSpace(options.CspNonceHttpContextItemKey))
        {
            return null;
        }

        if (!context.Items.TryGetValue(options.CspNonceHttpContextItemKey, out var value) || value is null)
        {
            return null;
        }

        var nonce = value as string ?? value.ToString();
        return string.IsNullOrWhiteSpace(nonce) ? null : nonce.Trim();
    }

    internal static string NormalizeLanguageCode(string language)
    {
        var trimmed = language.Trim();
        var separatorIndex = trimmed.IndexOfAny(['-', '_']);
        var twoLetter = (separatorIndex > 0 ? trimmed[..separatorIndex] : trimmed).ToLowerInvariant();

        return twoLetter is "nb" or "nn" ? "no" : twoLetter;
    }

    private static bool ContainsAnyIgnoreCase(StringValues values, params string[] targets)
    {
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            foreach (var target in targets)
            {
                if (value.Trim().Equals(target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsTruthy(StringValues values)
    {
        foreach (var value in values)
        {
            if (value is null)
            {
                continue;
            }

            var trimmed = value.Trim();
            if (trimmed.Equals("1", StringComparison.Ordinal) ||
                trimmed.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTruthyOrFlag(StringValues values)
    {
        foreach (var value in values)
        {
            if (value is null)
            {
                continue;
            }

            var trimmed = value.Trim();
            if (trimmed.Length == 0 ||
                trimmed.Equals("1", StringComparison.Ordinal) ||
                trimmed.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
