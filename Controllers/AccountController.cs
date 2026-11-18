using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Text.Encodings.Web;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Models.ViewModels.Account;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Shipping;
using TellaStore.Settings;

namespace TellaStore.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ApplicationDbContext _context;
    private readonly IOptions<AppSettings> _settings;
    private readonly IEmailSender _emailSender;
    private readonly IAddressService _addressService;
    private readonly IConfiguration _configuration;

    public AccountController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext context,
        IOptions<AppSettings> settings,
        IEmailSender emailSender,
        IAddressService addressService,
        IConfiguration configuration)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _context = context;
        _settings = settings;
        _emailSender = emailSender;
        _addressService = addressService;
        _configuration = configuration;
    }

    private bool RequireConfirmedAccount =>
        _configuration.GetValue("Identity:RequireConfirmedAccount", true);

    [HttpGet]
    public IActionResult Register() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            FirstName = model.FirstName,
            LastName = model.LastName,
            EmailConfirmed = !RequireConfirmedAccount
        };

        var result = await _userManager.CreateAsync(user, model.Password);
        if (result.Succeeded)
        {
            await _userManager.AddToRoleAsync(user, "Customer");

            if (RequireConfirmedAccount)
            {
                // B4 — إرسال إيميل تفعيل الحساب. لا نرمي Exception عند فشل الإرسال،
                // بل نعرض رسالة للمستخدم مع إمكانية إعادة الإرسال (مسار ResendConfirmationEmail).
                await SendConfirmationEmailAsync(user);
                TempData["Success"] = "تم إنشاء حسابك بنجاح! برجاء منك تأكيد البريد الإلكتروني وأعد تسجيل الدخول. إن لم تجد الإيميل، يمكنك إعادة إرساله من صفحة تأكيد البريد.";
            }
            else
            {
                TempData["Success"] = "تم إنشاء حسابك بنجاح! يمكنك تسجيل الدخول الآن.";
            }

            return RedirectToAction(nameof(Login));
        }

        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);
        return View(model);
    }

    // B4 — مسار إعادة إرسال رابط تأكيد البريد. يكسر فخ «عدم وصول الإيميل» الذي
    // يحبس المستخدم خارج التطبيق (RequireConfirmedAccount = true) دون مخرج.
    [HttpGet]
    public IActionResult ResendConfirmationEmail() => View();

    [HttpPost, ValidateAntiForgeryToken]
    [EnableRateLimiting("login")] // Same brute-force protection as login
    public async Task<IActionResult> ResendConfirmationEmail(ResendConfirmationEmailViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email);
        // لأسباب أمنية (عدم كشف وجود الحساب) نعرض نفس الرسالة دائمًا.
        if (user != null && !user.EmailConfirmed)
        {
            await SendConfirmationEmailAsync(user);
        }

        TempData["Success"] = "إن كان الحساب موجودًا وغير مُؤكَّد، فقد تم إرسال رابط التأكيد إلى بريدك.";
        return RedirectToAction(nameof(Login));
    }

    /// <summary>
    /// B4 — يبني رابط التأكيد ويرسل إيميل تأكيد البريد للمستخدم.
    /// EmailSender يلتزم بعدم رمي Exception عند فشل SMTP، لكننا نسجّل الخطأ داخليًا.
    /// هذا المسار يُستخدم في التسجيل وإعادة الإرسال.
    /// </summary>
    private async Task SendConfirmationEmailAsync(ApplicationUser user)
    {
        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var confirmationLink = Url.Action(
            "ConfirmEmail",
            "Account",
            new { userId = user.Id, token },
            Request.Scheme);

        var safeConfirmationLink = HtmlEncoder.Default.Encode(confirmationLink ?? string.Empty);
        var safeName = HtmlEncoder.Default.Encode(user.FirstName);

        var emailBody = $"""
            <!DOCTYPE html>
            <html lang="ar" dir="rtl">
            <head>
                <meta charset="UTF-8">
                <meta name="viewport" content="width=device-width, initial-scale=1.0">
                <title>تأكيد البريد الإلكتروني</title>
            </head>
            <body style="margin:0;padding:0;background-color:#f3f4f6;font-family:'Tahoma','Arial',sans-serif;direction:rtl;text-align:right;">
                <div style="padding:32px 16px;">
                    <div style="max-width:600px;margin:0 auto;background-color:#ffffff;border-radius:18px;overflow:hidden;box-shadow:0 10px 30px rgba(15,23,42,0.08);">
                        <div style="background-color:#111827;padding:24px;text-align:center;">
                            <h1 style="margin:0;color:#ffffff;font-size:30px;">طِلّة</h1>
                        </div>
                        <div style="padding:32px 28px;color:#1f2937;">
                            <h2 style="margin:0 0 16px;font-size:24px;color:#111827;">أهلاً {safeName}،</h2>
                            <p style="margin:0 0 16px;font-size:16px;line-height:1.9;">
                                شكرًا لتسجيلك في متجر طِلّة. لتفعيل حسابك والبدء في التسوق، برجاء تأكيد بريدك الإلكتروني من خلال الزر التالي:
                            </p>
                            <div style="text-align:center;margin:32px 0;">
                                <a href="{safeConfirmationLink}" style="display:inline-block;background-color:#c26d3a;color:#ffffff;text-decoration:none;padding:16px 32px;border-radius:12px;font-size:17px;font-weight:700;">
                                    تأكيد البريد الإلكتروني
                                </a>
                            </div>
                            <p style="margin:0 0 12px;font-size:14px;line-height:1.8;color:#4b5563;">
                                إذ واجهت أي مشكلة مع الزر، يمكنك نسخ الرابط التالي وفتحه في المتصفح:
                            </p>
                            <p style="margin:0 0 24px;font-size:14px;line-height:1.8;word-break:break-word;">
                                <a href="{safeConfirmationLink}" style="color:#c26d3a;">{safeConfirmationLink}</a>
                            </p>
                            <p style="margin:0;font-size:13px;line-height:1.8;color:#6b7280;">
                                إذ لم تقم بإنشاء حساب تجاهل هذا الإيميل.
                            </p>
                        </div>
                        <div style="padding:18px 24px;background-color:#f9fafb;text-align:center;color:#6b7280;font-size:13px;">
                            مع تحيات فريق طِلّة
                        </div>
                    </div>
                </div>
            </body>
            </html>
            """;

        await _emailSender.SendEmailAsync(user.Email!, "تأكيد البريد الإلكتروني - طِلّة", emailBody);
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    // SEC2 — تفعيل سياسة Rate Limiting "login" على تسجيل الدخول لمنع Brute Force
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user != null && !user.IsActive)
        {
            ModelState.AddModelError(string.Empty, "هذا الحساب موقوف. تواصل مع الإدارة.");
            return View(model);
        }

        if (RequireConfirmedAccount && user != null && !user.EmailConfirmed)
        {
            // SEC1/B4 — لو الحساب مش مفعّل، نوقف المستخدم. لمحاولة إعادة إرسال الإيميل
            // بدل ما نضيّع وقته في رسالة خطأ عامة (Email-Confirmation Trap).
            TempData["Info"] = "يرجى تأكيد بريدك الإلكتروني أولًا. يمكنك طلب إعادة إرسال التفعيل من صفحة تأكيد البريد أو التواصل مع الدعم.";
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            model.Email, model.Password, model.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            // SEC1 — إجبار الأدمن على تغيير كلمة المرور عند أول دخول إذا أُنشئ من بيانات أولية
            if (user != null && user.MustChangePassword)
            {
                TempData["Warning"] = "لأسباب أمنية، يجب تغيير كلمة المرور الافتراضية قبل المتابعة.";
                return RedirectToAction(nameof(ChangePassword));
            }

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            if (user != null)
            {
                if (await _userManager.IsInRoleAsync(user, "Admin"))
                    return RedirectToAction("Index", "AdminDashboard", new { area = "Admin" });
                if (await _userManager.IsInRoleAsync(user, "Delivery"))
                    return RedirectToAction("Index", "Delivery");
            }

            return RedirectToAction("Index", "Home");
        }

        if (result.IsLockedOut)
            ModelState.AddModelError(string.Empty, "الحساب محظور مؤقتًا بسبب محاولات متكررة. حاول مرة أخرى بعد 15 دقيقة");
        else if (result.IsNotAllowed)
            ModelState.AddModelError(string.Empty, "يجب تأكيد بريدك الإلكتروني أولاً قبل تسجيل الدخول.");
        else
            ModelState.AddModelError(string.Empty, "بريد إلكتروني أو كلمة مرور غير صحيحة");

        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [Authorize, HttpGet]
    public async Task<IActionResult> Profile()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();

        var ordersCount = await _context.Orders.CountAsync(o => o.UserId == user.Id);
        var wishlistCount = await _context.WishlistItems.CountAsync(w => w.UserId == user.Id);
        var addressesCount = await _context.Addresses.CountAsync(a => a.UserId == user.Id && !a.IsDeleted);

        return View(new ProfileViewModel
        {
            FirstName = user.FirstName,
            LastName = user.LastName,
            PhoneNumber = user.PhoneNumber,
            Email = user.Email!,
            CreatedAt = user.CreatedAt,
            OrdersCount = ordersCount,
            WishlistCount = wishlistCount,
            AddressesCount = addressesCount
        });
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(ProfileViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();
        user.FirstName = model.FirstName;
        user.LastName = model.LastName;
        user.PhoneNumber = model.PhoneNumber;
        await _userManager.UpdateAsync(user);
        TempData["Success"] = "تم تحديث بياناتك بنجاح";
        return RedirectToAction(nameof(Profile));
    }

    [Authorize, HttpGet]
    public async Task<IActionResult> Addresses()
    {
        var userId = _userManager.GetUserId(User)!;
        var addresses = await _addressService.GetUserAddressesAsync(userId);
        return View(addresses);
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAddress([Bind("Label,Street,City,Governorate,IsDefault")] Address model)
    {
        var userId = _userManager.GetUserId(User)!;

        ModelState.Remove(nameof(model.UserId));
        ModelState.Remove(nameof(model.User));
        if (!EgyptGovernorates.IsValid(model.Governorate))
            ModelState.AddModelError(nameof(model.Governorate), "يرجى اختيار محافظة صحيحة من القائمة.");

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "البيانات المدخلة غير صالحة. ترجى تعبئة الحقول المطلوبة بشكل صحيح.";
            return RedirectToAction(nameof(Addresses));
        }

        model.Governorate = EgyptGovernorates.TryGetCanonical(model.Governorate)!;
        model.UserId = userId;
        var success = await _addressService.AddAddressAsync(userId, model);
        if (!success)
        {
            TempData["Error"] = $"لا يمكن إضافة أكثر من {_settings.Value.MaxAddressesPerUser} عناوين";
            return RedirectToAction(nameof(Addresses));
        }

        TempData["Success"] = "تم إضافة العنوان بنجاح";
        return RedirectToAction(nameof(Addresses));
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAddress(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        await _addressService.DeleteAddressAsync(userId, id);
        return RedirectToAction(nameof(Addresses));
    }

    // P1 FIX: إجراء مفقود كان الـView ينادي عليه (SetDefaultAddress) فيرجع 404.
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefaultAddress(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var success = await _addressService.SetDefaultAsync(userId, id);

        TempData[success ? "Success" : "Error"] = success
            ? "تم تعيين العنوان كافتراضي"
            : "تعذر العثور على العنوان";

        return RedirectToAction(nameof(Addresses));
    }

    [Authorize, HttpGet]
    public async Task<IActionResult> EditAddress(int id)
    {
        var userId = _userManager.GetUserId(User)!;
        var address = await _addressService.GetAddressForEditAsync(userId, id);
        if (address == null) return NotFound();
        return View(address);
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditAddress(int id, [Bind("Label,Street,City,Governorate,IsDefault")] Address model)
    {
        var userId = _userManager.GetUserId(User)!;

        ModelState.Remove(nameof(model.UserId));
        ModelState.Remove(nameof(model.User));
        if (!EgyptGovernorates.IsValid(model.Governorate))
            ModelState.AddModelError(nameof(model.Governorate), "يرجى اختيار محافظة صحيحة من القائمة.");

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        model.Governorate = EgyptGovernorates.TryGetCanonical(model.Governorate)!;
        model.UserId = userId;
        var success = await _addressService.EditAddressAsync(userId, id, model);
        if (!success) return NotFound();

        TempData["Success"] = "تم تحديث العنوان بنجاح";
        return RedirectToAction(nameof(Addresses));
    }

    [Authorize, HttpGet]
    public IActionResult ChangePassword() => View();

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return NotFound();

        var result = await _userManager.ChangePasswordAsync(
            user, model.CurrentPassword, model.NewPassword);

        if (result.Succeeded)
        {
            // SEC1 — إلغاء إلزامية تغيير كلمة المرور بعد نجاح التغيير
            user.MustChangePassword = false;
            await _userManager.UpdateAsync(user);

            await _signInManager.RefreshSignInAsync(user);
            TempData["Success"] = "تم تغيير كلمة المرور بنجاح";
            return RedirectToAction(nameof(Profile));
        }

        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);

        return View(model);
    }

    [HttpGet]
    public IActionResult ForgotPassword() => View();

    [HttpPost, ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user != null)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var callbackUrl = Url.Action("ResetPassword", "Account", new { token, email = model.Email }, Request.Scheme);
            await _emailSender.SendEmailAsync(
                model.Email,
                "إعادة تعيين كلمة المرور",
                $"<p>لإعادة تعيين كلمة مرورك، <a href='{callbackUrl}'>اضغط هنا</a>.</p>");
        }

        TempData["Success"] = "إذا كان الحساب موجودًا، فقد تم إرسال رابط إعادة التعيين لبريدك الإلكتروني.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult ResetPassword(string token, string email)
    {
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(email)) return BadRequest();
        return View(new ResetPasswordViewModel { Token = token, Email = email });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user == null) return RedirectToAction(nameof(Login));

        var result = await _userManager.ResetPasswordAsync(user, model.Token, model.NewPassword);
        if (result.Succeeded)
        {
            TempData["Success"] = "تم إعادة تعيين كلمة المرور بنجاح. يمكنك تسجيل الدخول الآن.";
            return RedirectToAction(nameof(Login));
        }

        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error.Description);

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> ConfirmEmail(string userId, string token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
        {
            TempData["Error"] = "رابط تأكيد البريد الإلكتروني غير صالح.";
            return RedirectToAction(nameof(Login));
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            TempData["Error"] = "لم يتم العثور على المستخدم المطلوب.";
            return RedirectToAction(nameof(Login));
        }

        var result = await _userManager.ConfirmEmailAsync(user, token);
        if (result.Succeeded)
        {
            TempData["Success"] = "تم تأكيد بريدك الإلكتروني بنجاح. يمكنك تسجيل الدخول الآن.";
            return RedirectToAction(nameof(Login));
        }

        TempData["Error"] = "تعذر تأكيد البريد الإلكتروني. ربما انتهت صلاحية الرابط أو تم استخدامه من قبل.";
        return RedirectToAction(nameof(Login));
    }

    [Route("access-denied")]
    public IActionResult AccessDenied() => View();
}
