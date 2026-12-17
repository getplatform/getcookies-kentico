using System.Net;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace GetCookies.Kentico.TagHelpers;

/// <summary>
/// Renders an accessible button (&lt;getcookies-preferences-button /&gt;) that opens the GetCookies preference center.
/// </summary>
[HtmlTargetElement("getcookies-preferences-button")]
public sealed class GetCookiesPreferencesButtonTagHelper : TagHelper
{
    private const string OpenPreferencesOnClick =
        "if(window.GetCookies){if(typeof window.GetCookies.openPreferences==='function'){window.GetCookies.openPreferences();}else if(typeof window.GetCookies.showPreferences==='function'){window.GetCookies.showPreferences();}else if(typeof window.GetCookies.show==='function'){window.GetCookies.show();}}";

    [HtmlAttributeName("label")]
    public string Label { get; set; } = "Cookie settings";

    [HtmlAttributeName("class")]
    public string? CssClass { get; set; }

    [HtmlAttributeName("id")]
    public string? Id { get; set; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        output.TagName = "button";
        output.TagMode = TagMode.StartTagAndEndTag;

        output.Attributes.SetAttribute("type", "button");
        output.Attributes.SetAttribute("data-getcookies-action", "preferences");
        output.Attributes.SetAttribute("onclick", OpenPreferencesOnClick);

        if (!string.IsNullOrWhiteSpace(Id))
        {
            output.Attributes.SetAttribute("id", Id.Trim());
        }

        if (!string.IsNullOrWhiteSpace(CssClass))
        {
            output.Attributes.SetAttribute("class", CssClass.Trim());
        }

        var childContent = await output.GetChildContentAsync().ConfigureAwait(false);
        if (!childContent.IsEmptyOrWhiteSpace)
        {
            output.Content.SetHtmlContent(childContent);
        }
        else
        {
            var labelText = string.IsNullOrWhiteSpace(Label) ? "Cookie settings" : Label;
            output.Content.SetHtmlContent(WebUtility.HtmlEncode(labelText));
        }
    }
}
