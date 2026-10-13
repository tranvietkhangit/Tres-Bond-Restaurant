using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class Reservation
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Vui lòng xác định khách hàng")]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser? User { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn ngày giờ đặt bàn")]
        public DateTime ReservationDateTime { get; set; }

        [Range(1, 12,
            ErrorMessage = "Số lượng khách phải từ 1 đến 12 người")]
        public int GuestCount { get; set; }

        // Lượt phục vụ buổi tối
        [Range(1, int.MaxValue,
            ErrorMessage = "Vui lòng chọn lượt phục vụ")]
        public int DinnerSlotId { get; set; }

        public DinnerSlot? DinnerSlot { get; set; }

        // Bàn được phân, có thể chưa xác định
        public int? RestaurantTableId { get; set; }

        public RestaurantTable? RestaurantTable { get; set; }

        [StringLength(500,
            ErrorMessage = "Yêu cầu đặc biệt không được vượt quá 500 ký tự")]
        public string? SpecialRequests { get; set; }

        // Thông tin liên hệ khách nhập ở bước "Thông tin cá nhân"
        // khi đặt bàn. Có thể khác tài khoản đăng nhập (đặt giúp người khác).
        // Nullable để các lượt đặt cũ vẫn hợp lệ sau khi thêm cột.
        [StringLength(100)]
        public string? ContactName { get; set; }

        [StringLength(20)]
        public string? ContactPhone { get; set; }

        [StringLength(256)]
        public string? ContactEmail { get; set; }

        // Pending, Confirmed, Rejected, Cancelled,
        // CheckedIn, Completed, NoShow
        [Required]
        [RegularExpression(
            "^(Pending|Confirmed|Rejected|Cancelled|CheckedIn|Completed|NoShow)$",
            ErrorMessage = "Trạng thái đặt bàn không hợp lệ")]
        public string Status { get; set; } = "Pending";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}