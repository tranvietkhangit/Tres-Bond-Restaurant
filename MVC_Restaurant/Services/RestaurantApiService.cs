using System.Net.Http.Json;
using MVC_Restaurant.Models;

namespace MVC_Restaurant.Services
{
    public class RestaurantApiService
    {
        private readonly HttpClient _httpClient;

        public RestaurantApiService(
            IHttpClientFactory httpClientFactory)
        {
            _httpClient = httpClientFactory
                .CreateClient("RestaurantAPI");
        }

        public async Task<bool> CheckConnectionAsync(
            CancellationToken cancellationToken = default)
        {
            using var response = await _httpClient.GetAsync(
                "swagger/index.html",
                cancellationToken);

            return response.IsSuccessStatusCode;
        }

        public async Task<bool> SendContactAsync(
            ContactViewModel model,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                model.FullName,
                model.Email,
                model.PhoneNumber,
                model.Subject,
                model.Message
            };

            using var response = await _httpClient.PostAsJsonAsync(
                "api/Contacts",
                request,
                cancellationToken);

            return response.IsSuccessStatusCode;
        }
        public async Task<HttpResponseMessage> RegisterAsync(
    RegisterViewModel model,
    CancellationToken cancellationToken = default)
        {
            var request = new
            {
                FullName = model.FullName.Trim(),
                Email = model.Email.Trim(),
                model.Password
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/Register",
                request,
                cancellationToken);
        }

        public async Task<HttpResponseMessage> LoginAsync(
            LoginViewModel model,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                Email = model.Email.Trim(),
                model.Password
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/Login",
                request,
                cancellationToken);
        }
        public async Task<HttpResponseMessage> VerifyEmailOtpAsync(
    string email,
    string otp,
    CancellationToken cancellationToken = default)
        {
            var request = new
            {
                Email = email.Trim(),
                Otp = otp.Trim()
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/VerifyEmailOtp",
                request,
                cancellationToken);
        }

        // Gửi lại OTP xác minh email
        public async Task<HttpResponseMessage> ResendEmailOtpAsync(
            string email,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                Email = email.Trim()
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/ResendEmailOtp",
                request,
                cancellationToken);
        }

        // Yêu cầu OTP đặt lại mật khẩu
        public async Task<HttpResponseMessage> ForgotPasswordAsync(
            string email,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                Email = email.Trim()
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/ForgotPassword",
                request,
                cancellationToken);
        }

        // Xác minh OTP đặt lại mật khẩu
        public async Task<HttpResponseMessage> VerifyResetPasswordOtpAsync(
            string email,
            string otp,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                Email = email.Trim(),
                Otp = otp.Trim()
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/VerifyResetPasswordOtp",
                request,
                cancellationToken);
        }

        // Gửi lại OTP đặt lại mật khẩu
        public async Task<HttpResponseMessage> ResendResetPasswordOtpAsync(
            string email,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                Email = email.Trim()
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/ResendResetPasswordOtp",
                request,
                cancellationToken);
        }

        // Đặt lại mật khẩu
        public async Task<HttpResponseMessage> ResetPasswordAsync(
            string email,
            string resetToken,
            string newPassword,
            string confirmPassword,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                Email = email.Trim(),
                ResetToken = resetToken,
                NewPassword = newPassword,
                ConfirmPassword = confirmPassword
            };

            return await _httpClient.PostAsJsonAsync(
                "api/Auth/ResetPassword",
                request,
                cancellationToken);
        }
    }
}
