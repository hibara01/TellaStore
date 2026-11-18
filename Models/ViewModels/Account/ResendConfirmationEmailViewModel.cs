using System.ComponentModel.DataAnnotations;

namespace TellaStore.Models.ViewModels.Account;

// B4 — نموذج إعادة إرسال رابط تأكيد البريد الإلكتروني.
// يكسر فخ «عدم وصول الإيميل» الذي يحبس المستخدم خارج التطبيق.
public class ResendConfirmationEmailViewModel
{
    [Required(ErrorMessage = "البريد الإلكتروني مطلوب")]
    [EmailAddress(ErrorMessage = "بريد إلكتروني غير صحيح")]
    public string Email { get; set; } = string.Empty;
}
