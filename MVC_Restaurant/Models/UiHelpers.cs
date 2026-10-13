using System.Globalization;

namespace MVC_Restaurant
{
    // Nhãn tiếng Việt và định dạng dùng chung cho các View.
    public static class UiHelpers
    {
        public static string ReservationStatusText(string? status) =>
            status switch
            {
                "Pending" => "Chờ thanh toán cọc",
                "Confirmed" => "Đã xác nhận",
                "CheckedIn" => "Khách đã đến",
                "Completed" => "Hoàn thành",
                "Cancelled" => "Đã hủy",
                "Rejected" => "Đã từ chối",
                "NoShow" => "Không đến",
                _ => status ?? "—"
            };

        public static string PaymentStatusText(string? status) =>
            status switch
            {
                "Pending" => "Đang chờ",
                "Succeeded" => "Thành công",
                "Failed" => "Thất bại",
                _ => status ?? "—"
            };

        public static string PaymentMethodText(string? method) =>
            method switch
            {
                "BankTransfer" => "Chuyển khoản (PayOS)",
                "Cash" => "Tiền mặt",
                _ => method ?? "—"
            };

        public static string TransactionTypeText(string? type) =>
            type switch
            {
                "Payment" => "Thanh toán",
                "Refund" => "Hoàn tiền",
                _ => type ?? "—"
            };

        public static string StatusCss(string? status) =>
            (status ?? "unknown").ToLowerInvariant();

        public static string Money(decimal amount) =>
            amount.ToString("N0", new CultureInfo("vi-VN")) + " ₫";

        // Dữ liệu API lưu giờ UTC (không kèm hậu tố) -> giờ Việt Nam.
        public static DateTime ToVn(DateTime utc)
        {
            var value = DateTime.SpecifyKind(utc, DateTimeKind.Utc);

            foreach (var id in new[]
            {
                "SE Asia Standard Time", "Asia/Ho_Chi_Minh"
            })
            {
                try
                {
                    return TimeZoneInfo.ConvertTimeFromUtc(
                        value, TimeZoneInfo.FindSystemTimeZoneById(id));
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }

            return value.AddHours(7);
        }

        public static string Dt(DateTime? utc) =>
            utc.HasValue
                ? ToVn(utc.Value).ToString("dd/MM/yyyy HH:mm")
                : "—";
    }
}
