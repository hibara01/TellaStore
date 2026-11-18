using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services.Helpers;

// F-063: Extracted shared admin form lookup logic
public static class AdminFormHelper
{
    public static async Task PopulateFormLookupsAsync(Controller controller, ApplicationDbContext context, IFileService fileService, int? selectedCategoryId = null)
    {
        controller.ViewBag.Categories = new SelectList(
            await context.Categories.Where(c => !c.IsDeleted && c.IsActive).OrderBy(c => c.SortOrder).ToListAsync(),
            "Id", "Name", selectedCategoryId
        );
        controller.ViewBag.AllowedImageExtensions = string.Join(", ", fileService.GetAllowedImageExtensions());
    }
}
