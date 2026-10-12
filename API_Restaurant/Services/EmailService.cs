using System.Net;
using System.Net.Mail;

namespace API_Restaurant.Services
{
    public class EmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;

        public EmailService(
            IConfiguration configuration,
            ILogger<EmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendOtpEmailAsync(
            string recipientEmail,
            string otp,
            string purpose)
        {
            var settings = _configuration.GetSection("EmailSettings");

            var smtpHost = settings["SmtpHost"];
            var smtpPortText = settings["SmtpPort"];
            var senderEmail = settings["Email"];
            var senderPassword = settings["Password"];
            var senderName = settings["SenderName"] ?? "TRÈS BOND";

            if (string.IsNullOrWhiteSpace(smtpHost) ||
                !int.TryParse(smtpPortText, out var smtpPort) ||
                string.IsNullOrWhiteSpace(senderEmail) ||
                string.IsNullOrWhiteSpace(senderPassword))
            {
                throw new InvalidOperationException(
                    "Thiếu cấu hình EmailSettings trong User Secrets.");
            }

            var subject = purpose switch
            {
                "VerifyEmail" => "Xác minh email - TRÈS BOND",
                "ResetPassword" => "Đặt lại mật khẩu - TRÈS BOND",
                _ => "Mã xác minh - TRÈS BOND"
            };

            var actionText = purpose switch
            {
                "VerifyEmail" => "xác minh địa chỉ email",
                "ResetPassword" => "đặt lại mật khẩu",
                _ => "xác minh tài khoản"
            };

            var body = $"""
                <div style="font-family:Arial,sans-serif;max-width:560px;margin:auto;color:#26352c">
                    <h2 style="color:#24563b">TRÈS BOND</h2>
                    <p>Xin chào,</p>
                    <p>Bạn đang yêu cầu {WebUtility.HtmlEncode(actionText)}.</p>
                    <p>Mã OTP của bạn là:</p>
                    <div style="font-size:32px;font-weight:bold;letter-spacing:8px;
                                padding:18px;background:#f1f6f2;text-align:center">
                        {WebUtility.HtmlEncode(otp)}
                    </div>
                    <p>Mã có hiệu lực trong <strong>5 phút</strong> và chỉ sử dụng được một lần.</p>
                    <p>Nếu bạn không thực hiện yêu cầu này, hãy bỏ qua email.</p>
                    <p style="color:#777;font-size:12px">
                        Đây là email tự động, vui lòng không trả lời.
                    </p>
                </div>
                """;

            using var message = new MailMessage
            {
                From = new MailAddress(senderEmail, senderName),
                Subject = subject,
                Body = body,
                IsBodyHtml = true
            };

            message.To.Add(recipientEmail);

            using var client = new SmtpClient(smtpHost, smtpPort)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(
                    senderEmail,
                    senderPassword),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 15000
            };

            try
            {
                await client.SendMailAsync(message);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Không gửi được email OTP tới {Email}",
                    recipientEmail);

                throw;
            }
        }
    }
}
