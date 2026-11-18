using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.Entities;

public class SiteAppearanceSettings : BaseEntity
{
    [MaxLength(32)]
    public string ThemeName { get; set; } = "minimal";

    [MaxLength(24)]
    public string HeroBackgroundType { get; set; } = "image";

    [MaxLength(1024)]
    public string? HeroImageUrl { get; set; } = "https://images.unsplash.com/photo-1603400521630-9f2de124b33b?w=1800&q=90&auto=format&fit=crop";

    [MaxLength(1024)]
    public string? LoginImageUrl { get; set; } = "https://images.unsplash.com/photo-1490481651871-ab68de25d43d?w=800&q=80&auto=format&fit=crop";

    [MaxLength(1024)]
    public string? RegisterImageUrl { get; set; } = "https://images.unsplash.com/photo-1483985988355-763728e1935b?w=800&q=80&auto=format&fit=crop";

    [MaxLength(1024)]
    public string? CategoryImage1Url { get; set; } = "https://images.unsplash.com/photo-1617127365659-c47fa864d8bc?w=900&q=90&auto=format&fit=crop";

    [MaxLength(1024)]
    public string? CategoryImage2Url { get; set; } = "https://images.unsplash.com/photo-1523381210434-271e8be1f52b?w=900&q=90&auto=format&fit=crop";

    [MaxLength(1024)]
    public string? CategoryImage3Url { get; set; } = "https://images.unsplash.com/photo-1503944583220-79d8926ad5e2?w=900&q=90&auto=format&fit=crop";

    [MaxLength(16)]
    public string CornerStyle { get; set; } = "rounded";

    /// <summary>
    /// الوضع الافتراضي للمتجر: "light" نهاري، "dark" ليلي، "auto" يتبع إعداد جهاز الزائر.
    /// اختيار الزائر الصريح (زر الوضع الليلي) بيغلب الإعداد ده دايماً.
    /// </summary>
    [MaxLength(8)]
    public string DarkModePreference { get; set; } = "light";

    // Branding
    [MaxLength(100)]
    public string SiteName { get; set; } = "طِلّة";

    [MaxLength(1024)]
    public string? LogoUrl { get; set; }

    [MaxLength(256)]
    public string? LogoPublicId { get; set; }

    [MaxLength(1024)]
    public string? FaviconUrl { get; set; }

    [MaxLength(256)]
    public string? FaviconPublicId { get; set; }

    // Social Media URLs
    [MaxLength(500)]
    public string? FacebookUrl { get; set; }

    [MaxLength(500)]
    public string? TwitterUrl { get; set; }

    [MaxLength(500)]
    public string? InstagramUrl { get; set; }

    [MaxLength(500)]
    public string? LinkedInUrl { get; set; }

    [MaxLength(500)]
    public string? WhatsAppUrl { get; set; }

    [MaxLength(1000)]
    public string FooterText { get; set; } = "جميع الحقوق محفوظة © طِلّة";

    [MaxLength(10000)]
    public string? CustomCss { get; set; }
}
