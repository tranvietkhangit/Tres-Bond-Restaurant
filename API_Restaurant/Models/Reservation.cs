
using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class Reservation
    {
        public int Id { get; set; }

        // Khách hàng tạo đặt bàn
        [Required(ErrorMessage = "Vui lòng xác định khách hàng")]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser? User { get; set; }

        // Thời gian khách muốn đến nhà hàng
        [Required(ErrorMessage = "Vui lòng chọn ngày giờ đặt bàn")]
        public DateTime ReservationDateTime { get; set; }

        // Số lượng khách
        [Range(1, 12, ErrorMessage = "Số lượng khách phải từ 1 đến 12 người")]
        public int GuestCount { get; set; }

        // Bàn được phân công, có thể chưa xác định lúc mới đặt
        public int? RestaurantTableId { get; set; }

        public RestaurantTable? RestaurantTable { get; set; }

        // Yêu cầu đặc biệt của khách
        [StringLength(500, ErrorMessage = "Yêu cầu đặc biệt không được vượt quá 500 ký tự")]
        public string? SpecialRequests { get; set; }
        // Pending, Confirmed, Cancelled, Completed, NoShow
        [Required(ErrorMessage = "Trạng thái đặt bàn không được để trống")]
        [RegularExpression("^(Pending|Confirmed|Cancelled|Completed|NoShow)$", ErrorMessage = "Trạng thái đặt bàn không hợp lệ")]
        public string Status { get; set; } = "Pending";
        // Thời điểm tạo đặt bàn
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
