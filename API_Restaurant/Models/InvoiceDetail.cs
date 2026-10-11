using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class InvoiceDetail
    {
        public int Id { get; set; }

        [Required]
        public int InvoiceId { get; set; }
        public Invoice? Invoice { get; set; }

        [Required]
        public int OrderDetailId { get; set; }
        public OrderDetail? OrderDetail { get; set; }

        [Required]
        [StringLength(200)]
        public string MenuName { get; set; } = string.Empty;

        [Range(1, 100)]
        public int Quantity { get; set; }

        [Range(typeof(decimal), "0.01", "100000000")]
        public decimal UnitPrice { get; set; }

        [Range(typeof(decimal), "0.01", "1000000000")]
        public decimal Subtotal { get; set; }
    }
}