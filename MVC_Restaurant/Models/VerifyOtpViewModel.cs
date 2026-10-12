using System.ComponentModel.DataAnnotations;

namespace MVC_Restaurant.Models
{
    public class VerifyOtpViewModel
    {
        [Required(ErrorMessage = "Vui lòng nhập email.")]
        [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập mã OTP.")]
        [RegularExpression(@"^\d{6}$",
            ErrorMessage = "Mã OTP phải gồm đúng 6 chữ số.")]
        public string Otp { get; set; } = string.Empty;

        public string Purpose { get; set; } = "VerifyEmail";

        public int OtpExpiresInSeconds { get; set; } = 300;

        public int ResendAfterSeconds { get; set; } = 60;
    }
}