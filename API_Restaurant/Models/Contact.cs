using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class Contact
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
        [StringLength(100, ErrorMessage = "Họ và tên không được vượt quá 100 ký tự.")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập email.")]
        [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [Phone(ErrorMessage = "Số điện thoại không hợp lệ.")]
        [StringLength(20)]
        public string? PhoneNumber { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập chủ đề liên hệ.")]
        [StringLength(150, ErrorMessage = "Chủ đề không được vượt quá 150 ký tự.")]
        public string Subject { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập nội dung liên hệ.")]
        [StringLength(2000, MinimumLength = 10,
            ErrorMessage = "Nội dung phải từ 10 đến 2000 ký tự.")]
        public string Message { get; set; } = string.Empty;

        [StringLength(30)]
        public string Status { get; set; } = "Chưa xử lý";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}