using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Xml;
using TellaStore.Data;

namespace TellaStore.Controllers;

[AllowAnonymous]
public class SeoController : Controller
{
    private readonly ApplicationDbContext _context;

    public SeoController(ApplicationDbContext context)
    {
        _context = context;
    }

    // P1 FIX: sitemap.xml ديناميكي بدل رابط YOUR_DOMAIN الثابت
    [HttpGet("/sitemap.xml")]
    [ResponseCache(Duration = 3600)]
    public async Task<IActionResult> Sitemap()
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}";

        var productSlugs = await _context.Products
            .Where(p => !p.IsDeleted && p.IsActive)
            .OrderByDescending(p => p.UpdatedAt)
            .Select(p => new { p.Slug, p.UpdatedAt })
            .Take(10000)
            .ToListAsync();

        var categorySlugs = await _context.Categories
            .Where(c => !c.IsDeleted && c.IsActive)
            .Select(c => c.Slug)
            .ToListAsync();

        var settings = new XmlWriterSettings
        {
            Indent = true,
            Encoding = new UTF8Encoding(false),
            Async = false
        };

        // يُكتب إلى MemoryStream حتى يخرج إعلان <?xml encoding="utf-8"?> مطابقًا للترميز الفعلي
        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, settings))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");

            void AddUrl(string loc, string? lastMod = null, string? changeFreq = null)
            {
                writer.WriteStartElement("url");
                writer.WriteElementString("loc", loc);
                if (lastMod != null) writer.WriteElementString("lastmod", lastMod);
                if (changeFreq != null) writer.WriteElementString("changefreq", changeFreq);
                writer.WriteEndElement();
            }

            AddUrl($"{baseUrl}/", null, "daily");
            AddUrl($"{baseUrl}/Products", null, "daily");
            AddUrl($"{baseUrl}/Home/About", null, "monthly");
            AddUrl($"{baseUrl}/Home/Contact", null, "monthly");
            AddUrl($"{baseUrl}/Home/FAQ", null, "monthly");
            AddUrl($"{baseUrl}/Home/Privacy", null, "yearly");
            AddUrl($"{baseUrl}/Home/Terms", null, "yearly");
            AddUrl($"{baseUrl}/Home/Returns", null, "yearly");
            AddUrl($"{baseUrl}/Home/ShippingPolicy", null, "yearly");

            foreach (var slug in categorySlugs)
                AddUrl($"{baseUrl}/Products?categorySlug={Uri.EscapeDataString(slug)}", null, "weekly");

            foreach (var p in productSlugs)
                AddUrl($"{baseUrl}/products/{Uri.EscapeDataString(p.Slug)}",
                    p.UpdatedAt.ToString("yyyy-MM-dd"), "weekly");

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return File(ms.ToArray(), "application/xml; charset=utf-8");
    }

    // P1 FIX: robots.txt ديناميكي مرتبط بالدومين الفعلي
    [HttpGet("/robots.txt")]
    [ResponseCache(Duration = 3600)]
    public IActionResult Robots()
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var content = string.Join("\n",
            "User-agent: *",
            "Allow: /",
            "Disallow: /cart",
            "Disallow: /checkout",
            "Disallow: /orders",
            "Disallow: /account",
            "Disallow: /admin",
            "Disallow: /notifications",
            "Disallow: /wishlist",
            "",
            $"Sitemap: {baseUrl}/sitemap.xml");
        return Content(content, "text/plain", Encoding.UTF8);
    }
}
