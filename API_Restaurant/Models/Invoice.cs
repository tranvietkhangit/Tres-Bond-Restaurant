using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class Invoice
    {
        public int Id { get; set; }

        [Required]
        public int DiningSessionId { get; set; }
        public DiningSession? DiningSession { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Range(typeof(decimal), "0", "1000000000")]
        public decimal Subtotal { get; set; }

        [Required]
        [RegularExpression("^(Unpaid|Paid|Refunded|PartiallyRefunded)$",
            ErrorMessage = "Trạng thái thanh toán không hợp lệ")]
        public string PaymentStatus { get; set; } = "Unpaid";

        [RegularExpression("^(Cash|BankTransfer)$",
            ErrorMessage = "Phương thức thanh toán không hợp lệ")]
        public string? PaymentMethod { get; set; }

        public DateTime? PaidAt { get; set; }

        public ICollection<InvoiceDetail> InvoiceDetails { get; set; } = new List<InvoiceDetail>();
    }
}