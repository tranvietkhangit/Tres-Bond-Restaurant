using System.ComponentModel.DataAnnotations;

namespace MVC_Restaurant.Models
{
    public class ContactViewModel
    {
        [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
        [StringLength(100, ErrorMessage = "Họ tên không được vượt quá 100 ký tự.")]
        [Display(Name = "Họ và tên")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập email.")]
        [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
        [StringLength(254)]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Phone(ErrorMessage = "Số điện thoại không hợp lệ.")]
        [StringLength(20)]
        [Display(Name = "Số điện thoại")]
        public string? PhoneNumber { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập chủ đề.")]
        [StringLength(150, ErrorMessage = "Chủ đề không được vượt quá 150 ký tự.")]
        [Display(Name = "Chủ đề")]
        public string Subject { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập nội dung liên hệ.")]
        [StringLength(2000, MinimumLength = 10,
            ErrorMessage = "Nội dung phải từ 10 đến 2000 ký tự.")]
        [Display(Name = "Nội dung")]
        public string Message { get; set; } = string.Empty;
    }
}