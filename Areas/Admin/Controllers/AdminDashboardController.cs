using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using TellaStore.Data;
using TellaStore.Models.ViewModels.Admin;
using TellaStore.Services;
using TellaStore.Services.Interfaces;

namespace TellaStore.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
[Route("admin")]
public class AdminDashboardController : AdminBaseController
{
    private readonly IDashboardService _dashboardService;
    private readonly IProductService _productService;
    private readonly IDashboardCacheService _dashboardCacheService;
    private new readonly ILogger<AdminDashboardController> _logger;

    public AdminDashboardController(IDashboardService dashboardService, IProductService productService, ApplicationDbContext context, IDistributedCache cache, IDashboardCacheService dashboardCacheService, ILogger<AdminDashboardController> logger) : base(context, cache, logger)
    {
        _dashboardService = dashboardService;
        _productService = productService;
        _dashboardCacheService = dashboardCacheService;
        _logger = logger;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var model = await _dashboardCacheService.GetDashboardDataAsync(_dashboardService.GetDashboardDataAsync);
        ViewBag.LowStockCount = model.LowStockProducts.Count;
        return View(model);
    }
}
