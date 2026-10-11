using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class PaymentTransaction
    {
        public int Id { get; set; }

        [Required]
        public int InvoiceId { get; set; }
        public Invoice? Invoice { get; set; }

        // Payment = thanh toán, Refund = hoàn tiền
        [Required]
        [RegularExpression("^(Payment|Refund)$",
            ErrorMessage = "Loại giao dịch chỉ được là Payment hoặc Refund")]
        public string TransactionType { get; set; } = "Payment";

        // Cash = tiền mặt, BankTransfer = chuyển khoản
        [Required]
        [RegularExpression("^(Cash|BankTransfer)$",
            ErrorMessage = "Phương thức chỉ được là Cash hoặc BankTransfer")]
        public string PaymentMethod { get; set; } = string.Empty;

        [Range(typeof(decimal), "0.01", "1000000000",
            ErrorMessage = "Số tiền giao dịch phải lớn hơn 0")]
        public decimal Amount { get; set; }

        // Pending = chờ xác nhận, Succeeded = thành công, Failed = thất bại
        [Required]
        [RegularExpression("^(Pending|Succeeded|Failed)$",
            ErrorMessage = "Trạng thái giao dịch không hợp lệ")]
        public string Status { get; set; } = "Pending";

        [StringLength(100)]
        public string? ReferenceCode { get; set; }

        [StringLength(500)]
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? CompletedAt { get; set; }
    }
}