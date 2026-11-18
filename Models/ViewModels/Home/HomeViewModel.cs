using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Products;


namespace TellaStore.Models.ViewModels.Home;

public class HomeViewModel
{
    public List<ProductCardViewModel> FeaturedProducts { get; set; } = new();
    public List<ProductCardViewModel> LatestProducts { get; set; } = new();
    public List<ProductCardViewModel> BestSellerProducts { get; set; } = new();
    public List<HomeProductSectionViewModel> ProductSections { get; set; } = new();
    public List<Category> ParentCategories { get; set; } = new();
    public List<Discount> ActiveDiscounts { get; set; } = new();

    // صور بطاقات "تسوق حسب القسم" بترتيب الظهور — مصدرها إعدادات المظهر (قابلة للتعديل من لوحة التحكم)
    public List<string> CategoryImages { get; set; } = new();

    // قسم "آراء العملاء" في الصفحة الرئيسية — أحدث التقييمات المعتمدة ذات تعليق فعلي
    public List<TestimonialViewModel> Testimonials { get; set; } = new();
}

public class TestimonialViewModel
{
    public string CustomerName { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string Comment { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class HomeProductSectionViewModel
{
    public int CategoryId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public List<ProductCardViewModel> Products { get; set; } = new();
}
