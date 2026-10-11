using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class DiningSession
    {
        public int Id { get; set; }

        // Có thể null nếu khách đến trực tiếp (walk-in)
        public int? ReservationId { get; set; }
        public Reservation? Reservation { get; set; }

        // Bàn được sử dụng trong phiên dùng bữa
        [Required]
        public int RestaurantTableId { get; set; }
        public RestaurantTable? RestaurantTable { get; set; }

        // Khách hàng, có thể null với khách walk-in chưa có tài khoản
        public string? UserId { get; set; }
        public ApplicationUser? User { get; set; }

        // Thời điểm bắt đầu dùng bữa
        public DateTime StartedAt { get; set; } = DateTime.UtcNow;

        // Thời điểm kết thúc dùng bữa
        public DateTime? EndedAt { get; set; }

        // Active: đang dùng bữa
        // Completed: đã kết thúc
        [Required]
        [RegularExpression("^(Active|Completed)$", ErrorMessage = "Trạng thái chỉ được là Active hoặc Completed")]
        public string Status { get; set; } = "Active";
    }
}