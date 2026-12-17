using System.Net.Http.Headers;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GetCookies.Kentico;

/// <summary>
/// Dependency injection registration extensions for <c>GetCookies.Kentico</c>.
/// </summary>
public static class GetCookiesKenticoExtensions
{
    /// <summary>
    /// Registers GetCookies services, TagHelperComponents, and typed HTTP client using configuration binding.
    /// </summary>
    public static IServiceCollection AddGetCookiesKentico(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName = "GetCookies")
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        if (string.IsNullOrWhiteSpace(sectionName))
        {
            throw new ArgumentException("Configuration section name cannot be empty.", nameof(sectionName));
        }

        services.Configure<GetCookiesKenticoOptions>(configuration.GetSection(sectionName));
        return AddGetCookiesKenticoCore(services);
    }

    /// <summary>
    /// Registers GetCookies services, TagHelperComponents, and typed HTTP client using programmatic configuration.
    /// </summary>
    public static IServiceCollection AddGetCookiesKentico(
        this IServiceCollection services,
        Action<GetCookiesKenticoOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.Configure(configure);
        return AddGetCookiesKenticoCore(services);
    }

    private static IServiceCollection AddGetCookiesKenticoCore(IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        services.AddHttpClient<IGetCookiesKenticoClient, GetCookiesKenticoClient>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<GetCookiesKenticoOptions>>().Value;
            var baseUrl = string.IsNullOrWhiteSpace(opts.ApiUrl)
                ? "https://api.getcookies.co"
                : opts.ApiUrl.Trim().TrimEnd('/');

            client.BaseAddress = new Uri(baseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(10);

            var token = opts.ResolveApiToken();
            if (!string.IsNullOrWhiteSpace(token))
            {
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);
                client.DefaultRequestHeaders.TryAddWithoutValidation("X-API-Key", token);
            }
        });

        services.TryAddEnumerable(
            ServiceDescriptor.Transient<ITagHelperComponent, GetCookiesHeadTagHelperComponent>());

        return services;
    }
}
