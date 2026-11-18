using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services.Interfaces;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class AdminAppearanceController : AdminBaseController
{
    // نفس الـ Tag المعرّف في policy "catalog" داخل Program.cs
    private const string CatalogCacheTag = "catalog";

    private readonly IAppearanceService _appearanceService;
    private readonly IOutputCacheStore _outputCacheStore;

    public AdminAppearanceController(ApplicationDbContext context, IDistributedCache cache, ILogger<AdminAppearanceController> logger, IAppearanceService appearanceService, IOutputCacheStore outputCacheStore)
        : base(context, cache, logger)
    {
        _appearanceService = appearanceService;
        _outputCacheStore = outputCacheStore;
    }

    // الصفحة الرئيسية وصفحات الكاتالوج مخزّنة بـ OutputCache (5 دقائق) ومضمّن فيها الـ CSS variables
    // والثيم والشعار. بدون إبطال الكاش الزائر بيشوف النسخة القديمة حتى 5 دقائق بعد الحفظ.
    private async Task EvictStorefrontCacheAsync()
    {
        try
        {
            await _outputCacheStore.EvictByTagAsync(CatalogCacheTag, HttpContext.RequestAborted);
        }
        catch (Exception ex)
        {
            // فشل إبطال الكاش ما ينفعش يكسر عملية الحفظ نفسها — الكاش هينتهي تلقائياً بعد 5 دقائق
            _logger.LogWarning(ex, "تعذّر إبطال OutputCache بعد تغيير إعدادات المظهر");
        }
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "إعدادات المظهر";
        return View(await _appearanceService.GetViewModelAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset()
    {
        await _appearanceService.ResetAsync();
        await EvictStorefrontCacheAsync();
        if (Request.Headers.XRequestedWith == "XMLHttpRequest")
            return Json(new { success = true, message = "تم إعادة ضبط إعدادات المظهر إلى الوضع الافتراضي." });
        TempData["Success"] = "تم إعادة ضبط إعدادات المظهر إلى الوضع الافتراضي.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(AppearanceSettingsViewModel model)
    {
        ViewData["Title"] = "إعدادات المظهر";

        if (!ModelState.IsValid)
        {
            var errors = ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .Select(e => new {
                    Field = e.Key,
                    Messages = e.Value!.Errors.Select(err => err.ErrorMessage).ToList()
                })
                .ToList();

            var distinctMessages = errors.SelectMany(e => e.Messages).Distinct().ToList();
            var arabicMessage = "يرجى تصحيح الأخطاء التالية:\n" +
                string.Join("\n", distinctMessages);

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(new {
                    success = false,
                    message = arabicMessage,
                    errors = errors
                });

            TempData["Error"] = arabicMessage;
            return View(model);
        }

        try
        {
            await _appearanceService.UpdateAsync(model);
            await EvictStorefrontCacheAsync();
        }
        catch (ArgumentException ex)
        {
            // أخطاء رفع الصور (حجم/نوع الملف) رسائلها عربية وواضحة للمستخدم
            _logger.LogWarning(ex, "ملف غير صالح أثناء حفظ إعدادات المظهر");
            var fileMsg = $"تعذّر رفع الملف: {ex.Message}";

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(new { success = false, message = fileMsg });

            TempData["Error"] = fileMsg;
            return View(model);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ أثناء حفظ إعدادات المظهر");

            var errorMsg = "حدث خطأ غير متوقع أثناء الحفظ. يرجى المحاولة مرة أخرى.";

            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(new { success = false, message = errorMsg });

            TempData["Error"] = errorMsg;
            return View(model);
        }

        if (Request.Headers.XRequestedWith == "XMLHttpRequest")
            return Json(new { success = true, message = "تم حفظ إعدادات المظهر وتطبيقها على الموقع." });

        TempData["Success"] = "تم حفظ إعدادات المظهر وتطبيقها على الموقع.";
        return RedirectToAction(nameof(Index));
    }
}
