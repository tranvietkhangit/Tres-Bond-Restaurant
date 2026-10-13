using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using MVC_Restaurant.Models;

namespace MVC_Restaurant.Services
{
    public class RestaurantApiService
    {
        private readonly HttpClient _httpClient;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public RestaurantApiService(
            IHttpClientFactory httpClientFactory,
            IHttpContextAccessor httpContextAccessor)
        {
            _httpClient = httpClientFactory
                .CreateClient("RestaurantAPI");
            _httpContextAccessor = httpContextAccessor;
        }

        // Gọi API kèm JWT đã lưu trong cookie đăng nhập (SRS mục 4, 5).
        public async Task<ApiResult> SendAsync(
            HttpMethod method,
            string url,
            object? body = null,
            CancellationToken cancellationToken = default)
        {
            var httpContext = _httpContextAccessor.HttpContext;

            var token = httpContext == null
                ? null
                : await httpContext.GetTokenAsync("access_token");

            using var request = new HttpRequestMessage(method, url);

            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);
            }

            if (body != null)
            {
                request.Content = JsonContent.Create(body);
            }

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            var text = await response.Content.ReadAsStringAsync(
                cancellationToken);

            return new ApiResult(response.StatusCode, text);
        }

        // Gọi API với nội dung tùy ý (multipart/form-data khi upload ảnh món).
        public async Task<ApiResult> SendContentAsync(
            HttpMethod method,
            string url,
            HttpContent content,
            CancellationToken cancellationToken = default)
        {
            var httpContext = _httpContextAccessor.HttpContext;

            var token = httpContext == null
                ? null
                : await httpContext.GetTokenAsync("access_token");

            using var request = new HttpRequestMessage(method, url)
            {
                Content = content
            };

            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await _httpClient.SendAsync(
                request, cancellationToken);

            var text = await response.Content.ReadAsStringAsync(
                cancellationToken);

            return new ApiResult(response.StatusCode, text);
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

    // Kết quả thô từ API: mã HTTP + nội dung JSON.
    public sealed record ApiResult(HttpStatusCode StatusCode, string Body)
    {
        public bool IsSuccess => (int)StatusCode is >= 200 and < 300;
        public bool IsUnauthorized =>
            StatusCode == HttpStatusCode.Unauthorized;
        public bool IsForbidden =>
            StatusCode == HttpStatusCode.Forbidden;

        private static readonly JsonSerializerOptions JsonOptions =
            new() { PropertyNameCaseInsensitive = true };

        public T? Read<T>()
        {
            if (string.IsNullOrWhiteSpace(Body))
                return default;

            try
            {
                return JsonSerializer.Deserialize<T>(Body, JsonOptions);
            }
            catch (JsonException)
            {
                return default;
            }
        }

        // Lấy trường "message" do API trả về (nếu có).
        public string? Message
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Body))
                    return null;

                try
                {
                    using var doc = JsonDocument.Parse(Body);

                    if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                        doc.RootElement.TryGetProperty(
                            "message", out var m) &&
                        m.ValueKind == JsonValueKind.String)
                    {
                        return m.GetString();
                    }
                }
                catch (JsonException)
                {
                }

                return null;
            }
        }
    }
}
