using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class Order
    {
        public int Id { get; set; }

        [Required]
        public int DiningSessionId { get; set; }
        public DiningSession? DiningSession { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Required]
        [RegularExpression("^(Pending|Preparing|Served|Cancelled)$", ErrorMessage = "Trạng thái đơn gọi món không hợp lệ")]
        public string Status { get; set; } = "Pending";
        public ICollection<OrderDetail> OrderDetails { get; set; } = new List<OrderDetail>();
    }
}
