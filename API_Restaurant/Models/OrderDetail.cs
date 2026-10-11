using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class OrderDetail
    {
        public int Id { get; set; }

        [Required]
        public int OrderId { get; set; }
        public Order? Order { get; set; }

        [Required]
        public int MenuId { get; set; }
        public Menu? Menu { get; set; }

        [Range(1, 100, ErrorMessage = "Số lượng món phải từ 1 đến 100")]
        public int Quantity { get; set; }

        [Range(typeof(decimal), "0.01", "100000000",
            ErrorMessage = "Đơn giá phải lớn hơn 0")]
        public decimal UnitPrice { get; set; }
    }
}