using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using API_Restaurant.Data;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Services;

/// <summary>
/// Gửi biên nhận thương mại (không phải hóa đơn VAT điện tử).
/// Chỉ gọi sau khi giao dịch database đã commit thành công.
/// </summary>
public sealed class InvoiceReceiptService
{
    private readonly RestaurantDbContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<InvoiceReceiptService> _logger;

    public InvoiceReceiptService(RestaurantDbContext db, IConfiguration config,
        ILogger<InvoiceReceiptService> logger)
    {
        _db = db; _config = config; _logger = logger;
    }

    public async Task<bool> SendPaidReceiptAsync(int invoiceId)
    {
        var invoice = await _db.Invoices.AsNoTracking()
            .Include(x => x.InvoiceDetails)
            .Include(x => x.DiningSession)
            .ThenInclude(x => x!.Reservation)
            .FirstOrDefaultAsync(x => x.Id == invoiceId);
        if (invoice == null || invoice.PaymentStatus != "Paid")
            return false;

        var session = invoice.DiningSession;
        var reservation = session?.Reservation;
        var recipient = reservation?.ContactEmail;
        if (string.IsNullOrWhiteSpace(recipient) && session?.UserId != null)
            recipient = await _db.Users.AsNoTracking()
                .Where(u => u.Id == session.UserId)
                .Select(u => u.Email).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(recipient))
        {
            _logger.LogWarning("Invoice {InvoiceId}: no customer email", invoiceId);
            return false;
        }

        var settings = _config.GetSection("EmailSettings");
        var host = settings["SmtpHost"];
        var sender = settings["Email"];
        var password = settings["Password"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(sender) ||
            string.IsNullOrWhiteSpace(password) ||
            !int.TryParse(settings["SmtpPort"], out var port))
        {
            _logger.LogWarning("Invoice {InvoiceId}: SMTP not configured", invoiceId);
            return false;
        }

        var deposit = reservation == null ? 0m :
            await _db.PaymentTransactions.AsNoTracking()
                .Where(t => t.ReservationId == reservation.Id &&
                    t.TransactionType == "Payment" && t.Status == "Succeeded")
                .SumAsync(t => (decimal?)t.Amount) ?? 0m;
        var applied = Math.Min(invoice.Subtotal, deposit);
        var due = Math.Max(0m, invoice.Subtotal - applied);
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        static string H(string? value) => WebUtility.HtmlEncode(value ?? "");
        string Money(decimal value) => value.ToString("N0", vi) + " đ";
        var rows = new StringBuilder();
        foreach (var item in invoice.InvoiceDetails)
            rows.Append("<tr><td style='padding:9px;border-bottom:1px solid #ddd'>")
                .Append(H(item.MenuName)).Append("</td><td style='padding:9px;text-align:center'>")
                .Append(item.Quantity).Append("</td><td style='padding:9px;text-align:right'>")
                .Append(Money(item.UnitPrice)).Append("</td><td style='padding:9px;text-align:right'>")
                .Append(Money(item.Subtotal)).Append("</td></tr>");

        var html = $"""
            <div style="font:15px Arial,sans-serif;max-width:680px;margin:auto;color:#26392c">
            <h1 style="color:#b28a44">TRÈS BOND</h1>
            <h2>Biên nhận thanh toán #{invoice.Id}</h2>
            <p>Xin chào {H(reservation?.ContactName ?? "quý khách")},</p>
            <p>Cảm ơn quý khách đã dùng bữa tại nhà hàng.</p>
            <p>Ngày thanh toán: {H(invoice.PaidAt?.ToString("dd/MM/yyyy HH:mm") ?? "")}<br>
            Phương thức: {H(invoice.PaymentMethod == "Cash" ? "Tiền mặt" : "Chuyển khoản")}</p>
            <table style="width:100%;border-collapse:collapse"><thead><tr>
            <th style="text-align:left">Món ăn</th><th>SL</th><th>Đơn giá</th><th>Thành tiền</th>
            </tr></thead><tbody>{rows}</tbody></table>
            <p>Tổng món: <b>{Money(invoice.Subtotal)}</b></p>
            <p>Tiền cọc đã khấu trừ: <b>{Money(applied)}</b></p>
            <p>Số tiền thanh toán cuối bữa: <b>{Money(due)}</b></p>
            <p style="font-size:12px;color:#666">Đây là biên nhận thanh toán, không phải hóa đơn điện tử thuế GTGT.</p>
            </div>
            """;

        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(sender, settings["SenderName"] ?? "TRÈS BOND"),
                Subject = $"TRÈS BOND - Biên nhận thanh toán #{invoice.Id}",
                Body = html,
                IsBodyHtml = true
            };
            message.To.Add(new MailAddress(recipient));
            using var smtp = new SmtpClient(host, port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(sender, password),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 15000
            };
            await smtp.SendMailAsync(message);
            _logger.LogInformation("Receipt sent for invoice {InvoiceId}", invoiceId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Receipt email failed for invoice {InvoiceId}", invoiceId);
            return false;
        }
    }
}
