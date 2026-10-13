using System.ComponentModel.DataAnnotations;

namespace MVC_Restaurant.Models.Booking
{
    // Dữ liệu trình duyệt gửi lên MVC khi đặt bàn.
    // MVC chỉ kiểm tra hình thức; API mới là nơi quyết định khả dụng.
    public class BookingCreateRequest
    {
        [Required(ErrorMessage = "Vui lòng chọn ngày đặt bàn")]
        [RegularExpression(@"^\d{4}-\d{2}-\d{2}$",
            ErrorMessage = "Ngày đặt bàn không hợp lệ")]
        public string ReservationDate { get; set; } = string.Empty;

        [Range(1, int.MaxValue,
            ErrorMessage = "Vui lòng chọn khung giờ hợp lệ")]
        public int DinnerSlotId { get; set; }

        [Range(1, 12,
            ErrorMessage = "Số khách phải từ 1 đến 12 người")]
        public int GuestCount { get; set; }

        [Range(1, int.MaxValue,
            ErrorMessage = "Vui lòng chọn bàn hợp lệ")]
        public int RestaurantTableId { get; set; }

        [StringLength(500,
            ErrorMessage = "Yêu cầu đặc biệt không được vượt quá 500 ký tự")]
        public string? SpecialRequests { get; set; }

        // Bước "Thông tin cá nhân".
        [Required(ErrorMessage = "Vui lòng nhập họ tên")]
        [StringLength(100,
            ErrorMessage = "Họ tên không được vượt quá 100 ký tự")]
        public string ContactName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập số điện thoại")]
        [RegularExpression(@"^(0|\+84)[\d\s.\-]{9,13}$",
            ErrorMessage = "Số điện thoại không hợp lệ")]
        public string ContactPhone { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập email")]
        [EmailAddress(ErrorMessage = "Email không hợp lệ")]
        [StringLength(256,
            ErrorMessage = "Email không được vượt quá 256 ký tự")]
        public string ContactEmail { get; set; } = string.Empty;
    }

    // Dữ liệu hiển thị ở bước nhập thông tin cá nhân.
    public class BookingDetailsViewModel
    {
        public string ReservationDate { get; set; } = string.Empty;
        public int DinnerSlotId { get; set; }
        public string SlotName { get; set; } = string.Empty;
        public int GuestCount { get; set; }
        public int RestaurantTableId { get; set; }
        public string TableName { get; set; } = string.Empty;
        public int TableCapacity { get; set; }
        public string? SpecialRequests { get; set; }

        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
    }

    // Thông tin lượt đặt (từ GetReservationById) cho trang thanh toán/thành công.
    public class ReservationSummaryViewModel
    {
        public int Id { get; set; }
        public DateTime ReservationDateTime { get; set; }
        public int GuestCount { get; set; }
        public string? DinnerSlotName { get; set; }
        public string? TableName { get; set; }
        public string? SpecialRequests { get; set; }
        public string? ContactName { get; set; }
        public string? ContactPhone { get; set; }
        public string? ContactEmail { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class CheckoutViewModel
    {
        public DepositStatusViewModel Deposit { get; set; } = new();
        public ReservationSummaryViewModel? Reservation { get; set; }
        public int RemainingSeconds { get; set; }
    }

    public class MyReservationItem
    {
        public int Id { get; set; }
        public DateTime ReservationDateTime { get; set; }
        public int GuestCount { get; set; }
        public string? DinnerSlotName { get; set; }
        public string? TableName { get; set; }
        public string? SpecialRequests { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        // Điền thêm từ GetReservationDeposit (chỉ với lượt đang Pending).
        public bool CanPay { get; set; }
        public DateTime? PaymentExpiresAtUtc { get; set; }
    }

    public class MyReservationsEnvelope
    {
        public List<MyReservationItem> Data { get; set; } = new();
    }

    public class DepositStatusViewModel
    {
        public int TransactionId { get; set; }
        public int? ReservationId { get; set; }
        public decimal Amount { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? ReservationStatus { get; set; }
        public DateTime? ExpiresAtUtc { get; set; }
        public bool CanPay { get; set; }
        public string? CheckoutUrl { get; set; }

        // Chuỗi VietQR do PayOS trả về (dùng để vẽ mã QR trên trang thanh toán).
        public string? QrCode { get; set; }
        public long? OrderCode { get; set; }
        public int RemainingSeconds { get; set; }
    }
}
