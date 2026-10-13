using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class PaymentTransaction
    {
        public int Id { get; set; }

        // Giao dịch thanh toán hóa đơn (nếu có)
        public int? InvoiceId { get; set; }
        public Invoice? Invoice { get; set; }

        // Giao dịch đặt cọc cho lượt đặt bàn (nếu có)
        public int? ReservationId { get; set; }
        public Reservation? Reservation { get; set; }

        // Payment = thanh toán, Refund = hoàn tiền
        [Required]
        [RegularExpression("^(Payment|Refund)$")]
        public string TransactionType { get; set; } = "Payment";

        // Cash = tiền mặt, BankTransfer = chuyển khoản
        [Required]
        [RegularExpression("^(Cash|BankTransfer)$")]
        public string PaymentMethod { get; set; } = "BankTransfer";

        [Range(typeof(decimal), "0.01", "1000000000")]
        public decimal Amount { get; set; }

        // Pending = chờ xác nhận, Succeeded = thành công, Failed = thất bại
        [Required]
        [RegularExpression("^(Pending|Succeeded|Failed)$")]
        public string Status { get; set; } = "Pending";

        // Mã giao dịch tham chiếu
        [StringLength(100)]
        public string? ReferenceCode { get; set; }

        // Mã đơn hàng PayOS
        public long? PayOSOrderCode { get; set; }

        // Thông tin trả về từ PayOS
        [StringLength(1000)]
        public string? CheckoutUrl { get; set; }

        [StringLength(1000)]
        public string? QrCode { get; set; }

        // Thời hạn thanh toán
        public DateTime? ExpiresAt { get; set; }

        [StringLength(500)]
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? CompletedAt { get; set; }
    }
}