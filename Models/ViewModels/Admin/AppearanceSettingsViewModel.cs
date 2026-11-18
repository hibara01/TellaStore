using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace TellaStore.Models.ViewModels.Admin;

public class AppearanceSettingsViewModel
{
    [Required(ErrorMessage = "الثيم مطلوب.")]
    [RegularExpression("^(minimal|luxury|emerald|nordic|violet)$", ErrorMessage = "يرجى اختيار ثيم صالح من الخيارات المتاحة.")]
    [Display(Name = "الثيم المعتمد")]
    public string ThemeName { get; set; } = "minimal";

    [Required(ErrorMessage = "نوع خلفية البانر مطلوب.")]
    [RegularExpression("^(image|color)$", ErrorMessage = "نوع خلفية البانر غير صالح.")]
    public string HeroBackgroundType { get; set; } = "image";

    [SecureUrl]
    [Display(Name = "صورة البانر")]
    public string? HeroImageUrl { get; set; }

    public IFormFile? HeroImageFile { get; set; }

    [SecureUrl]
    [Display(Name = "صورة صفحة الدخول")]
    public string? LoginImageUrl { get; set; }

    public IFormFile? LoginImageFile { get; set; }

    [SecureUrl]
    [Display(Name = "صورة إنشاء الحساب")]
    public string? RegisterImageUrl { get; set; }

    public IFormFile? RegisterImageFile { get; set; }

    [SecureUrl]
    [Display(Name = "صورة القسم الأول")]
    public string? CategoryImage1Url { get; set; }

    public IFormFile? CategoryImage1File { get; set; }

    [SecureUrl]
    [Display(Name = "صورة القسم الثاني")]
    public string? CategoryImage2Url { get; set; }

    public IFormFile? CategoryImage2File { get; set; }

    [SecureUrl]
    [Display(Name = "صورة القسم الثالث")]
    public string? CategoryImage3Url { get; set; }

    public IFormFile? CategoryImage3File { get; set; }

    [Required(ErrorMessage = "نمط استدارة الحواف مطلوب.")]
    [RegularExpression("^(rounded|pill|sharp)$", ErrorMessage = "نمط استدارة الحواف غير صالح.")]
    public string CornerStyle { get; set; } = "rounded";

    [Required(ErrorMessage = "الوضع الافتراضي للمتجر مطلوب.")]
    [RegularExpression("^(light|dark|auto)$", ErrorMessage = "الوضع الافتراضي غير صالح.")]
    [Display(Name = "الوضع الافتراضي للمتجر")]
    public string DarkModePreference { get; set; } = "light";

    // Branding
    [Required(ErrorMessage = "اسم المتجر مطلوب.")]
    [MaxLength(100, ErrorMessage = "اسم المتجر لا يجب أن يتجاوز 100 حرف.")]
    public string SiteName { get; set; } = "طِلّة";

    [SecureUrl]
    [Display(Name = "الشعار")]
    public string? LogoUrl { get; set; }

    public IFormFile? LogoFile { get; set; }

    public string? CurrentLogoUrl { get; set; }

    [SecureUrl]
    [Display(Name = "الأيقونة")]
    public string? FaviconUrl { get; set; }

    public IFormFile? FaviconFile { get; set; }

    public string? CurrentFaviconUrl { get; set; }

    public bool RemoveLogo { get; set; }
    public bool RemoveFavicon { get; set; }

    // Social Media
    [SecureUrl]
    [Display(Name = "فيسبوك")]
    public string? FacebookUrl { get; set; }

    [SecureUrl]
    [Display(Name = "تويتر / X")]
    public string? TwitterUrl { get; set; }

    [SecureUrl]
    [Display(Name = "إنستغرام")]
    public string? InstagramUrl { get; set; }

    [SecureUrl]
    [Display(Name = "لينكد إن")]
    public string? LinkedInUrl { get; set; }

    [SecureUrl(AllowPhoneNumber = true)]
    [Display(Name = "واتساب")]
    public string? WhatsAppUrl { get; set; }

    // Footer
    [Required(ErrorMessage = "نص التذييل مطلوب.")]
    [MaxLength(1000, ErrorMessage = "نص التذييل لا يجب أن يتجاوز 1000 حرف.")]
    public string FooterText { get; set; } = "جميع الحقوق محفوظة © طِلّة";

    // Custom CSS
    [MaxLength(10000, ErrorMessage = "كود CSS المخصص لا يجب أن يتجاوز 10000 حرف.")]
    public string? CustomCss { get; set; }
}
