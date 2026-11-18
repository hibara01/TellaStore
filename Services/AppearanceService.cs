using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.RegularExpressions;
using System.Text.Json;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

// F-065: Full AppearanceService implementation with extracted UploadAppearanceImageAsync helper.
// Replaces the 33-byte placeholder that was preventing compilation.
public class AppearanceService : IAppearanceService
{
    private readonly ApplicationDbContext _context;
    private readonly IFileService _fileService;
    private readonly IDistributedCache _cache;
    private const string CacheKey = "appearance_settings_v2"; // v2: DarkModePreference بدل IsDarkMode (يتجنّب قراءة JSON قديم من Redis)
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(60); // F-072: 60 min

    /// <summary>يرجّع light/dark/auto فقط؛ أي قيمة تانية (null/قديمة/غلط) تبقى light.</summary>
    public static string NormalizeDarkModePreference(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "dark" => "dark",
            "auto" => "auto",
            _ => "light"
        };


    // Default settings used by ResetAsync and first-run seeding
    private static readonly SiteAppearanceSettings Defaults = new()
    {
        ThemeName = "minimal",
        HeroBackgroundType = "image",
        HeroImageUrl = "https://images.unsplash.com/photo-1603400521630-9f2de124b33b?w=1800&q=90&auto=format&fit=crop",
        LoginImageUrl = "https://images.unsplash.com/photo-1490481651871-ab68de25d43d?w=800&q=80&auto=format&fit=crop",
        RegisterImageUrl = "https://images.unsplash.com/photo-1483985988355-763728e1935b?w=800&q=80&auto=format&fit=crop",
        CategoryImage1Url = "https://images.unsplash.com/photo-1617127365659-c47fa864d8bc?w=900&q=90&auto=format&fit=crop",
        CategoryImage2Url = "https://images.unsplash.com/photo-1523381210434-271e8be1f52b?w=900&q=90&auto=format&fit=crop",
        CategoryImage3Url = "https://images.unsplash.com/photo-1503944583220-79d8926ad5e2?w=900&q=90&auto=format&fit=crop",
        CornerStyle = "rounded",
        DarkModePreference = "light",
        SiteName = "طِلّة",
        FooterText = "جميع الحقوق محفوظة © طِلّة"
    };

    public AppearanceService(
        ApplicationDbContext context,
        IFileService fileService,
        IDistributedCache cache)
    {
        _context = context;
        _fileService = fileService;
        _cache = cache;
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Settings retrieval (cached)
    // ────────────────────────────────────────────────────────────────────────────────

    public async Task<SiteAppearanceSettings> GetSettingsAsync()
    {
        // F-072: Cache for 60 minutes to reduce DB round-trips
        var cached = await _cache.GetStringAsync(CacheKey);
        if (cached != null)
        {
            var settings = JsonSerializer.Deserialize<SiteAppearanceSettings>(cached);
            if (settings != null)
            {
                if (string.IsNullOrWhiteSpace(settings.ThemeName)) settings.ThemeName = "minimal";
                settings.DarkModePreference = NormalizeDarkModePreference(settings.DarkModePreference);
                return settings;
            }
        }

        var entity = await _context.SiteAppearanceSettings
            .AsNoTracking()
            .FirstOrDefaultAsync();

        if (entity == null)
        {
            // First run: seed defaults — P1 FIX: نُدرج نسخة جديدة بدل الكائن
            // الساكن Defaults (كان يُتتبَّع ويُعدَّل عبر الطلبات والـtests).
            entity = CreateDefaultsCopy();
            _context.SiteAppearanceSettings.Add(entity);
            await _context.SaveChangesAsync();
        }

        if (string.IsNullOrWhiteSpace(entity.ThemeName)) entity.ThemeName = "minimal";
        entity.DarkModePreference = NormalizeDarkModePreference(entity.DarkModePreference);

        await CacheSettingsAsync(entity);
        return entity;
    }

    /// <summary>ينسخ قيم الإعدادات الافتراضية إلى كائن جديد غير مشترك.</summary>
    private static SiteAppearanceSettings CreateDefaultsCopy() => new()
    {
        ThemeName = Defaults.ThemeName,
        HeroBackgroundType = Defaults.HeroBackgroundType,
        HeroImageUrl = Defaults.HeroImageUrl,
        LoginImageUrl = Defaults.LoginImageUrl,
        RegisterImageUrl = Defaults.RegisterImageUrl,
        CategoryImage1Url = Defaults.CategoryImage1Url,
        CategoryImage2Url = Defaults.CategoryImage2Url,
        CategoryImage3Url = Defaults.CategoryImage3Url,
        CornerStyle = Defaults.CornerStyle,
        DarkModePreference = Defaults.DarkModePreference,
        SiteName = Defaults.SiteName,
        FooterText = Defaults.FooterText
    };

    public async Task<AppearanceSettingsViewModel> GetViewModelAsync()
    {
        var settings = await GetSettingsAsync();

        return new AppearanceSettingsViewModel
        {
            ThemeName = string.IsNullOrWhiteSpace(settings.ThemeName) ? "minimal" : settings.ThemeName.Trim().ToLowerInvariant(),
            HeroBackgroundType = settings.HeroBackgroundType,
            HeroImageUrl = settings.HeroImageUrl,
            LoginImageUrl = settings.LoginImageUrl,
            RegisterImageUrl = settings.RegisterImageUrl,
            CategoryImage1Url = settings.CategoryImage1Url,
            CategoryImage2Url = settings.CategoryImage2Url,
            CategoryImage3Url = settings.CategoryImage3Url,
            CornerStyle = settings.CornerStyle,
            DarkModePreference = NormalizeDarkModePreference(settings.DarkModePreference),
            SiteName = settings.SiteName,
            LogoUrl = settings.LogoUrl,
            CurrentLogoUrl = settings.LogoUrl,
            FaviconUrl = settings.FaviconUrl,
            CurrentFaviconUrl = settings.FaviconUrl,
            FacebookUrl = settings.FacebookUrl,
            TwitterUrl = settings.TwitterUrl,
            InstagramUrl = settings.InstagramUrl,
            LinkedInUrl = settings.LinkedInUrl,
            WhatsAppUrl = settings.WhatsAppUrl,
            FooterText = settings.FooterText,
            CustomCss = settings.CustomCss
        };
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Update (handles 8+ image uploads via shared helper)
    // ────────────────────────────────────────────────────────────────────────────────

    public async Task UpdateAsync(AppearanceSettingsViewModel model)
    {
        var settings = await _context.SiteAppearanceSettings
            .FirstOrDefaultAsync();

        if (settings == null)
        {
            settings = new SiteAppearanceSettings();
            _context.SiteAppearanceSettings.Add(settings);
        }

        // ── Simple fields ──
        settings.ThemeName = string.IsNullOrWhiteSpace(model.ThemeName) ? "minimal" : model.ThemeName.Trim().ToLowerInvariant();
        settings.HeroBackgroundType = model.HeroBackgroundType;
        settings.CornerStyle = model.CornerStyle;
        settings.DarkModePreference = NormalizeDarkModePreference(model.DarkModePreference);
        settings.SiteName = model.SiteName;
        settings.FacebookUrl = model.FacebookUrl;
        settings.TwitterUrl = model.TwitterUrl;
        settings.InstagramUrl = model.InstagramUrl;
        settings.LinkedInUrl = model.LinkedInUrl;
        // أرقام الواتساب (01234567890 أو +20...) تتحول لرابط https://wa.me/... قبل الحفظ
        settings.WhatsAppUrl = SecureUrlAttribute.NormalizeWhatsApp(model.WhatsAppUrl);
        settings.FooterText = model.FooterText;

        // F-011: Sanitize CustomCss — strip <script> tags and event handlers
        settings.CustomCss = SanitizeCustomCss(model.CustomCss);

        // ── Image uploads (F-065: all use the shared UploadAppearanceImageAsync helper) ──

        // Hero image
        if (model.HeroImageFile != null)
        {
            var (url, _) = await UploadAppearanceImageAsync(model.HeroImageFile, "tella/hero");
            settings.HeroImageUrl = url;
        }
        else if (!string.IsNullOrWhiteSpace(model.HeroImageUrl))
        {
            settings.HeroImageUrl = model.HeroImageUrl;
        }

        // Login image
        if (model.LoginImageFile != null)
        {
            var (url, _) = await UploadAppearanceImageAsync(model.LoginImageFile, "tella/auth");
            settings.LoginImageUrl = url;
        }
        else if (!string.IsNullOrWhiteSpace(model.LoginImageUrl))
        {
            settings.LoginImageUrl = model.LoginImageUrl;
        }

        // Register image
        if (model.RegisterImageFile != null)
        {
            var (url, _) = await UploadAppearanceImageAsync(model.RegisterImageFile, "tella/auth");
            settings.RegisterImageUrl = url;
        }
        else if (!string.IsNullOrWhiteSpace(model.RegisterImageUrl))
        {
            settings.RegisterImageUrl = model.RegisterImageUrl;
        }

        // Category images
        if (model.CategoryImage1File != null)
        {
            var (url, _) = await UploadAppearanceImageAsync(model.CategoryImage1File, "tella/categories");
            settings.CategoryImage1Url = url;
        }
        else if (!string.IsNullOrWhiteSpace(model.CategoryImage1Url))
        {
            settings.CategoryImage1Url = model.CategoryImage1Url;
        }

        if (model.CategoryImage2File != null)
        {
            var (url, _) = await UploadAppearanceImageAsync(model.CategoryImage2File, "tella/categories");
            settings.CategoryImage2Url = url;
        }
        else if (!string.IsNullOrWhiteSpace(model.CategoryImage2Url))
        {
            settings.CategoryImage2Url = model.CategoryImage2Url;
        }

        if (model.CategoryImage3File != null)
        {
            var (url, _) = await UploadAppearanceImageAsync(model.CategoryImage3File, "tella/categories");
            settings.CategoryImage3Url = url;
        }
        else if (!string.IsNullOrWhiteSpace(model.CategoryImage3Url))
        {
            settings.CategoryImage3Url = model.CategoryImage3Url;
        }

        // ── Logo (upload / remove / URL) ──
        // حذف الشعار: يعمل سواء كان مرفوعاً محلياً (له PublicId) أو رابطاً خارجياً (بدون PublicId)
        if (model.RemoveLogo)
        {
            if (!string.IsNullOrEmpty(settings.LogoPublicId))
                await _fileService.DeleteImageAsync(settings.LogoPublicId);
            settings.LogoUrl = null;
            settings.LogoPublicId = null;
        }
        else if (model.LogoFile != null)
        {
            // Delete old logo if exists
            if (!string.IsNullOrEmpty(settings.LogoPublicId))
                await _fileService.DeleteImageAsync(settings.LogoPublicId);

            var (url, publicId) = await UploadAppearanceImageAsync(model.LogoFile, "tella/branding");
            settings.LogoUrl = url;
            settings.LogoPublicId = publicId;
        }
        else if (!string.IsNullOrWhiteSpace(model.LogoUrl))
        {
            // لو الرابط اتغيّر عن المخزّن، الملف المحلي القديم ما عادش مستخدم — نمسحه وما نسيبش PublicId قديم
            if (!string.Equals(settings.LogoUrl, model.LogoUrl, StringComparison.Ordinal)
                && !string.IsNullOrEmpty(settings.LogoPublicId))
            {
                await _fileService.DeleteImageAsync(settings.LogoPublicId);
                settings.LogoPublicId = null;
            }
            settings.LogoUrl = model.LogoUrl;
        }

        // ── Favicon (upload / remove / URL) ──
        if (model.RemoveFavicon)
        {
            if (!string.IsNullOrEmpty(settings.FaviconPublicId))
                await _fileService.DeleteImageAsync(settings.FaviconPublicId);
            settings.FaviconUrl = null;
            settings.FaviconPublicId = null;
        }
        else if (model.FaviconFile != null)
        {
            if (!string.IsNullOrEmpty(settings.FaviconPublicId))
                await _fileService.DeleteImageAsync(settings.FaviconPublicId);

            var (url, publicId) = await UploadAppearanceImageAsync(model.FaviconFile, "tella/branding");
            settings.FaviconUrl = url;
            settings.FaviconPublicId = publicId;
        }
        else if (!string.IsNullOrWhiteSpace(model.FaviconUrl))
        {
            if (!string.Equals(settings.FaviconUrl, model.FaviconUrl, StringComparison.Ordinal)
                && !string.IsNullOrEmpty(settings.FaviconPublicId))
            {
                await _fileService.DeleteImageAsync(settings.FaviconPublicId);
                settings.FaviconPublicId = null;
            }
            settings.FaviconUrl = model.FaviconUrl;
        }

        settings.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        // Invalidate cache
        await _cache.RemoveAsync(CacheKey);
        await CacheSettingsAsync(settings);
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Reset to defaults
    // ────────────────────────────────────────────────────────────────────────────────

    public async Task ResetAsync()
    {
        var settings = await _context.SiteAppearanceSettings
            .FirstOrDefaultAsync();

        if (settings == null)
        {
            settings = new SiteAppearanceSettings();
            _context.SiteAppearanceSettings.Add(settings);
        }

        // Delete uploaded local images for logo/favicon
        if (!string.IsNullOrEmpty(settings.LogoPublicId))
        {
            await _fileService.DeleteImageAsync(settings.LogoPublicId);
        }
        if (!string.IsNullOrEmpty(settings.FaviconPublicId))
        {
            await _fileService.DeleteImageAsync(settings.FaviconPublicId);
        }

        // Reset all fields to defaults
        settings.ThemeName = Defaults.ThemeName;
        settings.HeroBackgroundType = Defaults.HeroBackgroundType;
        settings.HeroImageUrl = Defaults.HeroImageUrl;
        settings.LoginImageUrl = Defaults.LoginImageUrl;
        settings.RegisterImageUrl = Defaults.RegisterImageUrl;
        settings.CategoryImage1Url = Defaults.CategoryImage1Url;
        settings.CategoryImage2Url = Defaults.CategoryImage2Url;
        settings.CategoryImage3Url = Defaults.CategoryImage3Url;
        settings.CornerStyle = Defaults.CornerStyle;
        settings.DarkModePreference = Defaults.DarkModePreference;
        settings.SiteName = Defaults.SiteName;
        settings.LogoUrl = null;
        settings.LogoPublicId = null;
        settings.FaviconUrl = null;
        settings.FaviconPublicId = null;
        settings.FacebookUrl = null;
        settings.TwitterUrl = null;
        settings.InstagramUrl = null;
        settings.LinkedInUrl = null;
        settings.WhatsAppUrl = null;
        settings.FooterText = Defaults.FooterText;
        settings.CustomCss = null;
        settings.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        await _cache.RemoveAsync(CacheKey);
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // CSS variables builder
    // ────────────────────────────────────────────────────────────────────────────────

    public string BuildCssVariables(SiteAppearanceSettings settings)
    {
        var (rSm, rMd, rLg, rXl, rBtn, rBase) = settings.CornerStyle?.ToLowerInvariant() switch
        {
            "sharp" => ("0px", "0px", "0px", "0px", "0px", "0px"),
            "pill" => ("12px", "20px", "28px", "36px", "999px", "999px"),
            _ => ("8px", "12px", "16px", "20px", "999px", "12px")
        };

        // Hero Background
        string heroBgCss;
        if (settings.HeroBackgroundType?.ToLowerInvariant() == "color")
        {
            // تدرج حقيقي مستمد من الثيم، بألوان ثابتة غير معتمدة على الوضع الليلي/النهاري
            // عشان النص الأبيض فوقه يفضل تباينه ≥ 4.5:1 في أي وضع (كان بيستخدم رمادي فاتح بتباين ~2.2:1).
            var (gradStart, gradEnd) = (settings.ThemeName ?? "minimal").Trim().ToLowerInvariant() switch
            {
                "luxury"  => ("#5F4724", "#876633"),
                "emerald" => ("#064E3B", "#047857"),
                "nordic"  => ("#1E3A8A", "#2563EB"),
                "violet"  => ("#4C1D95", "#7C3AED"),
                _         => ("#18181B", "#3F3F46")
            };
            heroBgCss = $"linear-gradient(135deg, {gradStart} 0%, {gradEnd} 100%)";
        }
        else if (!string.IsNullOrWhiteSpace(settings.HeroImageUrl))
        {
            heroBgCss = $"url('{EscapeCssUrl(settings.HeroImageUrl)}')";
        }
        else
        {
            heroBgCss = "linear-gradient(135deg, #18181B 0%, #27272A 100%)";
        }

        // Auth Backgrounds (Login & Register)
        var loginImgCss = !string.IsNullOrWhiteSpace(settings.LoginImageUrl)
            ? $"url('{EscapeCssUrl(settings.LoginImageUrl)}')"
            : "linear-gradient(135deg, #18181B 0%, #27272A 100%)";

        var registerImgCss = !string.IsNullOrWhiteSpace(settings.RegisterImageUrl)
            ? $"url('{EscapeCssUrl(settings.RegisterImageUrl)}')"
            : "linear-gradient(135deg, #18181B 0%, #27272A 100%)";

        return $@":root {{
  --radius-sm: {rSm};
  --radius-md: {rMd};
  --radius-lg: {rLg};
  --radius-xl: {rXl};
  --button-radius: {rBtn};
  --radius: {rBase};
  --hero-background: {heroBgCss};
  --auth-login-image: {loginImgCss};
  --auth-register-image: {registerImgCss};
}}";
    }

    private static string EscapeCssUrl(string url)
    {
        return url.Trim().Replace("'", "%27").Replace("\"", "%22").Replace("(", "%28").Replace(")", "%29");
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // F-065: Shared image upload helper — replaces 8+ repeated blocks
    // ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Uploads an appearance image to local storage via IFileService.
    /// Returns (secureUrl, publicId) tuple.
    /// </summary>
    private async Task<(string Url, string PublicId)> UploadAppearanceImageAsync(
        IFormFile file, string folder)
    {
        return await _fileService.UploadImageAsync(file, folder);
    }

    // ────────────────────────────────────────────────────────────────────────────────
    // Private helpers
    // ────────────────────────────────────────────────────────────────────────────────

    private async Task CacheSettingsAsync(SiteAppearanceSettings settings)
    {
        var json = JsonSerializer.Serialize(settings);
        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheDuration
        };
        await _cache.SetStringAsync(CacheKey, json, options);
    }

    // F-011 + P1 FIX: تعقيم CustomCss.
    // الثغرة الوحيدة الحقيقية هي كسر وسم <style> بـ "</style><script>...".
    // النسخة السابقة كانت تمسح كل علامات < و > فكانت تكسر CSS سليم (مثل الـ child combinator
    // في `.nav > li` كانت تبقى `.nav  li`). الحل الصح: تحييد علامة `<` فقط بـ \3C
    // (escape صالح في CSS) فلا يمكن لأي وسم HTML أن ينشأ أبداً، و`>` تبقى كما هي.
    private static string? SanitizeCustomCss(string? css)
    {
        if (string.IsNullOrWhiteSpace(css)) return null;

        // حماية الحقن: أي `<` يتحوّل لـ CSS escape — ينهي احتمال </style> و <script> و <!--
        css = css.Replace("<", "\\3C ");

        // Remove event-handler-like patterns (onload=, onclick=...) — مع \b عشان ما تكسرش [data-condition=...]
        css = Regex.Replace(
            css, @"\bon\w+\s*=", "",
            RegexOptions.IgnoreCase);

        // Remove javascript: URLs
        css = Regex.Replace(
            css, @"javascript\s*:", "",
            RegexOptions.IgnoreCase);

        // Remove expression() — old IE CSS expression injection
        css = Regex.Replace(
            css, @"expression\s*\(", "",
            RegexOptions.IgnoreCase);

        // Remove legacy behavior/-moz-binding vectors
        css = Regex.Replace(
            css, @"(behavior\s*:|binding\s*:)", "",
            RegexOptions.IgnoreCase);

        // Remove @import — prevents loading external stylesheets
        css = Regex.Replace(
            css, @"@import", "",
            RegexOptions.IgnoreCase);

        // Limit length
        if (css.Length > 10000)
            css = css[..10000];

        return css;
    }
}
