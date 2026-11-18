namespace TellaStore.Settings;

public class AppSettings
{
    public string StoreName { get; set; } = "طِلّة";
    public string StoreEmail { get; set; } = string.Empty;
    public int LowStockThreshold { get; set; } = 5;
    public int DeliveryCodeLength { get; set; } = 4;
    // E6: رفع MaxAddressesPerUser من 3 إلى 5
    public int MaxAddressesPerUser { get; set; } = 5;
    public int MaxProductImages { get; set; } = 6;
    // E8: رفع MaxLength للـ ImageUrls من 1024 إلى 2048
    public int MaxImageUrlLength { get; set; } = 2048;
    // E4: Social Media URLs
    public string? FacebookUrl { get; set; }
    public string? TwitterUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? LinkedInUrl { get; set; }
    // E5: Store Email في Footer من AppSettings
    public string FooterText { get; set; } = "جميع الحقوق محفوظة © طِلّة";
}
