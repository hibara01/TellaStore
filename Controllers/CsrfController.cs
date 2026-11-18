using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace TellaStore.Controllers;

/// <summary>
/// يعطي المتصفح CSRF token طازج لكل زائر.
/// السبب: صفحات الـ catalog (Home / Products) بتتخزن في الـ Output Cache ومشتركة بين الزوار،
/// فالـ token المكتوب جوّه الـ HTML بيبقى بتاع أول زائر وبيفشل مع أي زائر تاني (400 على السلة والمفضلة).
/// الـ endpoint ده مش بيتكاش أبدًا، وبيحط كوكي الـ antiforgery للزائر لو مش موجودة.
/// </summary>
public class CsrfController : Controller
{
    private readonly IAntiforgery _antiforgery;

    public CsrfController(IAntiforgery antiforgery)
    {
        _antiforgery = antiforgery;
    }

    [HttpGet("/csrf/token")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Token()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        return Json(new { token = tokens.RequestToken });
    }
}
