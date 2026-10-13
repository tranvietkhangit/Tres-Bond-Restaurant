using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class CreateReservationRequest
    {
        [Required(ErrorMessage = "Vui lòng chọn ngày đặt bàn")]
        public DateOnly ReservationDate { get; set; }

        [Range(1, int.MaxValue,
            ErrorMessage = "Vui lòng chọn khung giờ dùng bữa hợp lệ")]
        public int DinnerSlotId { get; set; }

        [Range(1, 12,
            ErrorMessage = "Số lượng khách phải từ 1 đến 12 người")]
        public int GuestCount { get; set; }

        [StringLength(500,
            ErrorMessage = "Yêu cầu đặc biệt không được vượt quá 500 ký tự")]
        public string? SpecialRequests { get; set; }

        // Thông tin liên hệ (kiểm tra chi tiết trong AddReservation
        // để trả message tiếng Việt thống nhất).
        [StringLength(100)]
        public string? ContactName { get; set; }

        [StringLength(20)]
        public string? ContactPhone { get; set; }

        [StringLength(256)]
        public string? ContactEmail { get; set; }

        [Range(1, int.MaxValue)]
        public int RestaurantTableId { get; set; }
    }
}