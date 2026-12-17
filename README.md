# GetCookies for Xperience by Kentico

GDPR/CCPA-compliant cookie consent management and live cookie declaration for **Xperience by Kentico** (.NET 8 and .NET 9) with **Google Consent Mode v2**, **Microsoft UET Consent Mode**, **CSP nonce support**, **Page Builder edit-mode suppression**, **TagHelpers**, and a **ViewComponent**.

Zero external NuGet dependencies — relies solely on `Microsoft.AspNetCore.App`, so it installs cleanly across all Xperience by Kentico monthly refreshes without `Kentico.Xperience.*` version pinning conflicts.

---

## Installation

```bash
dotnet add package GetCookies.Kentico
```

---

## Quick Start

### 1. Configure `appsettings.json`

Add a `GetCookies` section with your Domain ID from the [GetCookies dashboard](https://getcookies.co):

```json
{
  "GetCookies": {
    "DomainId": "your-domain-id",
    "EnableAutoBlocking": true,
    "EnableUetConsentMode": true,
    "AutoInjectHeadScript": true,
    "SuppressInAdminAndPageBuilder": true,
    "UseChannelCultureForDeclaration": true,
    "DefaultLanguage": "en",
    "DeclarationLayout": "accordion",
    "DeclarationColumns": "name,provider,duration,description",
    "DeclarationMode": "server",
    "DeclarationIncludeStyles": true,
    "DeclarationCacheMinutes": 30,
    "CspNonceHttpContextItemKey": "CspNonce"
  }
}
```

### 2. Register in `Program.cs`

```csharp
using GetCookies.Kentico;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGetCookiesKentico(builder.Configuration);
```

Or configure programmatically:

```csharp
builder.Services.AddGetCookiesKentico(options =>
{
    options.DomainId = "your-domain-id";
    options.DeclarationLayout = "table";
});
```

### 3. Enable TagHelpers in `_ViewImports.cshtml`

```razor
@addTagHelper *, GetCookies.Kentico
```

---

## Automatic `<head>` Injection & Page Builder Suppression

When `AutoInjectHeadScript` is `true` (default), `GetCookiesHeadTagHelperComponent` automatically injects the **synchronous** GetCookies loader script at the very top of `<head>` (`Order = int.MinValue`) on live-site requests:

```html
<script src="https://api.getcookies.co/api/v1/widget/loader.js?id=your-domain-id"
        data-platform="kentico"
        data-cfasync="false"
        data-no-optimize="1"
        data-no-defer="1"
        data-blocking="true"
        data-uet-consent="true"></script>
```

When `SuppressInAdminAndPageBuilder` is `true` (default), injection is automatically suppressed on:

- Xperience administration routes (`/admin` and `/admin/...`, while preserving live routes such as `/administration-tips`)
- Kentico internal system routes (`/kentico.*`)
- Page Builder edit and preview modes (`?viewmode=edit`, `?viewmode=preview`, `?kxp_pb_edit=1`, `?cmspreview`, or `HttpContext.Items["Kentico.PageBuilder.EditMode"] == true`)

### Manual `<getcookies-head />` TagHelper

If you prefer explicit placement or multi-channel domain ID overrides (with automatic deduplication if `AutoInjectHeadScript` is also enabled):

```razor
<head>
    <getcookies-head domain-id="@channelDomainId" />
    ...
</head>
```

---

## CSP Nonce Support

If your Xperience by Kentico application uses Content Security Policy nonces stored in `HttpContext.Items` (default key: `"CspNonce"`), `GetCookies.Kentico` automatically adds `nonce="..."` to injected `<script>` tags. Customize the item key via `CspNonceHttpContextItemKey`.

---

## Live Cookie Declaration (TagHelper & Page Builder ViewComponent)

> **Note:** Live Cookie Declaration requires a paid GetCookies plan ([getcookies.co/pricing](https://getcookies.co/pricing)). On free plans, `GetCookies.Kentico` gracefully outputs an HTML comment instead of throwing.

### Razor TagHelper

```razor
<getcookies-declaration
    language="en"
    layout="accordion"
    columns="name,provider,duration,description"
    mode="server"
    include-styles="true" />
```

- **Layouts:** `accordion`, `table`, `cards`, `flat`
- **Modes:** `server` (fetches HTML from GetCookies API and caches in `IMemoryCache`) or `embed` (renders `<div id="getcookies-declaration"></div>` + client-side script)
- **Channel Culture Mapping:** When `UseChannelCultureForDeclaration` is `true` (default) and `language` is omitted, `CultureInfo.CurrentUICulture` is used automatically (`nb` / `nn` map to `no`).

### Page Builder ViewComponent

Invoke `GetCookiesDeclaration` directly from any Xperience by Kentico Page Builder widget or Razor view — no external `.cshtml` view discovery required:

```razor
@await Component.InvokeAsync("GetCookiesDeclaration", new
{
    language = "en",
    layout = "table",
    mode = "server"
})
```

### Programmatic API (`IGetCookiesKenticoClient`)

Inject `IGetCookiesKenticoClient` to fetch typed `CookieDeclaration` JSON or rendered HTML directly in your services or Page Builder widget view models.

---

## Preferences Button TagHelper

Add a footer or privacy-page trigger button to reopen the GetCookies preference center:

```razor
<getcookies-preferences-button label="Cookie settings" class="btn btn-outline-secondary" />
```

---

## Paid Mode Admin Studio (`<getcookies-admin-studio />`)

Drop the self-contained Admin Studio TagHelper into an authenticated Xperience by Kentico admin view:

```razor
<getcookies-admin-studio />
<!-- or <getcookies-kentico-studio /> -->
```

- **1-Click Connect**: Captures `DomainId` and `PluginToken` (`gcpat_...`) automatically.
- **1-Click "Match My Site's Design"** (`MatchSiteStyleAsync`): Extracts your channel's palette, font, and corner radius and applies them to your live banner (Paid Mode).
- **Custom Banner Styling** (`UpdateAppearanceAsync`): Customize colors, layout (`box|banner|bar`), position, and border radius directly inside Xperience by Kentico (Paid Mode).
- **Always-Updated Cookie Page & Visibility Controls** (`UpdateDeclarationSettingsAsync`): Toggle which detected cookies appear in `<getcookies-declaration />` / `GetCookiesDeclaration` ViewComponent and automatically invalidate `IMemoryCache`.
- **Free / Unconnected Mode**: Displays a locked **Paid Mode Preview** with detected cookies and an **"Activate Paid Mode on GetCookies.co →"** CTA.

---

## Links & Support

- Website & Dashboard: [https://getcookies.co](https://getcookies.co)
- Issues & Feature Requests: [https://github.com/getplatform/getcookies-kentico/issues](https://github.com/getplatform/getcookies-kentico/issues)
- License: MIT
