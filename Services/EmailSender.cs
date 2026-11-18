using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using TellaStore.Settings;

namespace TellaStore.Services;

public class EmailSender : IEmailSender
{
    private readonly ILogger<EmailSender> _logger;
    private readonly EmailSettings _emailSettings;

    public EmailSender(ILogger<EmailSender> logger, IOptions<EmailSettings> emailSettings)
    {
        _logger = logger;
        _emailSettings = emailSettings.Value;
    }

    public async Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        // FIX #11 — لو الـ Email Settings مش مكتملة نـ Log تحذير ونرجع بدون Exception
        // ده بيمنع فشل الـ Registration/Login لو السيرفر مش مضبوط
        if (string.IsNullOrWhiteSpace(_emailSettings.Host) ||
            string.IsNullOrWhiteSpace(_emailSettings.FromEmail) ||
            string.IsNullOrWhiteSpace(_emailSettings.UserName) ||
            string.IsNullOrWhiteSpace(_emailSettings.Password))
        {
            _logger.LogWarning(
                "Email settings are incomplete. Skipping email to {Email} with subject: {Subject}. " +
                "Configure EmailSettings:Host, FromEmail, UserName, Password in appsettings.",
                email, subject);
            return; // نرجع بدون رمي Exception
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_emailSettings.FromName, _emailSettings.FromEmail));
            message.To.Add(MailboxAddress.Parse(email));
            message.Subject = subject;
            message.Body = new BodyBuilder
            {
                HtmlBody = htmlMessage
            }.ToMessageBody();

            using var smtpClient = new SmtpClient();
            // F-035: Set SMTP timeout to 10 seconds to prevent hanging registration
            smtpClient.Timeout = 10000;
            // P2 FIX: اختيار وضع التشفير حسب المنفذ — 465 يتطلب SslOnConnect،
            // أما 587/25 فيستخدمان STARTTLS. استخدام STARTTLS مع 465 يفشل دائمًا.
            var secureOptions = _emailSettings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;
            await smtpClient.ConnectAsync(_emailSettings.Host, _emailSettings.Port, secureOptions);
            await smtpClient.AuthenticateAsync(_emailSettings.UserName, _emailSettings.Password);
            await smtpClient.SendAsync(message);
            await smtpClient.DisconnectAsync(true);

            _logger.LogInformation("Email sent successfully to {Email}: {Subject}", email, subject);
        }
        catch (Exception ex)
        {
            // FIX #11 — نـ Log الخطأ لكن لا نرمي Exception
            // ده يمنع انهيار الـ Request الأساسي (Registration, ForgotPassword, إلخ)
            // بسبب فشل جانبي في الإيميل
            _logger.LogError(ex,
                "Failed to send email to {Email} with subject '{Subject}'. " +
                "The main operation will continue. Check SMTP configuration.",
                email, subject);

            // ملاحظة: لو أردت إيقاف التطبيق عند فشل الإيميل (في حالات معينة)
            // يمكن رفع Exception هنا. لكن في الغالب الأفضل عدم إيقاف الـ Flow.
        }
    }
}
