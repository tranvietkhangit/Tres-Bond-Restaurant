using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models;
using MVC_Restaurant.Services;

namespace MVC_Restaurant.Controllers
{
    public class AccountController : Controller
    {
        private readonly RestaurantApiService _apiService;

        public AccountController(RestaurantApiService apiService)
        {
            _apiService = apiService;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            return View(new LoginViewModel
            {
                ReturnUrl = returnUrl
            });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(
            LoginViewModel model,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                using var response = await _apiService.LoginAsync(
                    model, cancellationToken);

                var responseText = await response.Content.ReadAsStringAsync(
                    cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    var message = ReadMessage(responseText);
                    var isEmailNotConfirmed =
                        !string.IsNullOrWhiteSpace(message)
                        && (
                            message.Contains("email chưa xác minh",
                                StringComparison.OrdinalIgnoreCase)
                            || message.Contains("email chưa được xác minh",
                                StringComparison.OrdinalIgnoreCase)
                            || message.Contains("chưa xác thực email",
                                StringComparison.OrdinalIgnoreCase)
                            || message.Contains("email not confirmed",
                                StringComparison.OrdinalIgnoreCase)
                            || message.Contains("email is not confirmed",
                                StringComparison.OrdinalIgnoreCase)
                        );

                    if (isEmailNotConfirmed)
                    {
                        TempData["EmailNotConfirmed"] =
                            "Email của bạn chưa được xác minh. " +
                            "Hãy nhập mã OTP để hoàn tất xác minh.";

                        TempData["UnverifiedEmail"] = model.Email.Trim();
                    }
                    else
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            string.IsNullOrWhiteSpace(message)
                                ? "Đăng nhập không thành công. Vui lòng thử lại."
                                : message);
                    }

                    return View(model);
                }

                using var json = JsonDocument.Parse(responseText);
                var root = json.RootElement;

                var token = root.GetProperty("accessToken").GetString();

                if (string.IsNullOrWhiteSpace(token))
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "API không trả về token đăng nhập hợp lệ.");

                    return View(model);
                }

                var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
                var claims = jwt.Claims.ToList();

                var name = claims.FirstOrDefault(c =>
                    c.Type == ClaimTypes.Name)?.Value
                    ?? claims.FirstOrDefault(c =>
                        c.Type == "unique_name")?.Value
                    ?? model.Email;

                var email = claims.FirstOrDefault(c =>
                    c.Type == ClaimTypes.Email)?.Value
                    ?? model.Email;

                if (!claims.Any(c => c.Type == ClaimTypes.Name))
                    claims.Add(new Claim(ClaimTypes.Name, name));

                if (!claims.Any(c => c.Type == ClaimTypes.Email))
                    claims.Add(new Claim(ClaimTypes.Email, email));

                var identity = new ClaimsIdentity(
                    claims,
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    ClaimTypes.Name,
                    ClaimTypes.Role);

                var principal = new ClaimsPrincipal(identity);

                var properties = new AuthenticationProperties
                {
                    IsPersistent = false,
                    AllowRefresh = false,
                    ExpiresUtc = jwt.ValidTo
                };

                properties.StoreTokens(new[]
                {
                    new AuthenticationToken
                    {
                        Name = "access_token",
                        Value = token
                    }
                });

                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    principal,
                    properties);

                if (!string.IsNullOrWhiteSpace(model.ReturnUrl)
                    && Url.IsLocalUrl(model.ReturnUrl))
                {
                    return Redirect(model.ReturnUrl);
                }

                TempData["AccountSuccess"] = "Đăng nhập thành công!";
                return RedirectToAction("Index", "Home");
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể kết nối đến máy chủ. Vui lòng thử lại.");

                return View(model);
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Máy chủ phản hồi quá lâu. Vui lòng thử lại.");

                return View(model);
            }
            catch (JsonException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Phản hồi từ máy chủ không hợp lệ.");

                return View(model);
            }
            catch (ArgumentException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Token đăng nhập không hợp lệ.");

                return View(model);
            }
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            return View(new RegisterViewModel());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(
            RegisterViewModel model,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                using var response = await _apiService.RegisterAsync(
                    model, cancellationToken);

                var responseText = await response.Content.ReadAsStringAsync(
                    cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    AddRegistrationErrors(responseText);
                    return View(model);
                }
                return RedirectToAction(
     nameof(VerifyEmailOtp),
     new
     {
         email = model.Email.Trim()
     });
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể kết nối đến máy chủ. Vui lòng thử lại.");

                return View(model);
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Máy chủ phản hồi quá lâu. Vui lòng thử lại.");

                return View(model);
            }
        }

        private void AddRegistrationErrors(string responseText)
        {
            const string defaultMessage =
                "Đăng ký không thành công. Vui lòng kiểm tra lại thông tin.";

            if (string.IsNullOrWhiteSpace(responseText))
            {
                ModelState.AddModelError(string.Empty, defaultMessage);
                return;
            }

            string? apiMessage = null;
            bool hasFieldError = false;
            bool hasAnyError = false;

            try
            {
                using var json = JsonDocument.Parse(responseText);
                var root = json.RootElement;

                if (root.TryGetProperty("message", out var messageElement)
                    && messageElement.ValueKind == JsonValueKind.String)
                {
                    apiMessage = messageElement.GetString();
                }

                if (root.TryGetProperty("errors", out var errorsElement))
                {
                    if (errorsElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var property in errorsElement.EnumerateObject())
                        {
                            var field = MapRegistrationField(property.Name);

                            if (property.Value.ValueKind != JsonValueKind.Array)
                                continue;

                            foreach (var error in property.Value.EnumerateArray())
                            {
                                if (error.ValueKind != JsonValueKind.String)
                                    continue;

                                var errorMessage = error.GetString();

                                if (string.IsNullOrWhiteSpace(errorMessage))
                                    continue;

                                ModelState.AddModelError(field, errorMessage);
                                hasAnyError = true;

                                if (!string.IsNullOrEmpty(field))
                                    hasFieldError = true;
                            }
                        }
                    }
                    else if (errorsElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var error in errorsElement.EnumerateArray())
                        {
                            if (error.ValueKind != JsonValueKind.Object)
                                continue;

                            if (!error.TryGetProperty(
                                    "description", out var description)
                                || description.ValueKind != JsonValueKind.String)
                            {
                                continue;
                            }

                            var errorMessage = description.GetString();

                            if (string.IsNullOrWhiteSpace(errorMessage))
                                continue;

                            var field = string.Empty;

                            if (error.TryGetProperty("field", out var fieldElement)
                                && fieldElement.ValueKind == JsonValueKind.String)
                            {
                                field = MapRegistrationField(
                                    fieldElement.GetString() ?? "");
                            }

                            ModelState.AddModelError(field, errorMessage);
                            hasAnyError = true;

                            if (!string.IsNullOrEmpty(field))
                                hasFieldError = true;
                        }
                    }
                }

                if (!hasAnyError
                    && root.TryGetProperty("title", out var titleElement)
                    && titleElement.ValueKind == JsonValueKind.String)
                {
                    var title = titleElement.GetString();

                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        ModelState.AddModelError(string.Empty, title);
                        hasAnyError = true;
                    }
                }
            }
            catch (JsonException)
            {

            }

            if (!hasFieldError && !string.IsNullOrWhiteSpace(apiMessage))
            {
                ModelState.AddModelError(string.Empty, apiMessage);
                hasAnyError = true;
            }

            if (!hasAnyError)
            {
                ModelState.AddModelError(string.Empty, defaultMessage);
            }
        }

        private static string MapRegistrationField(string apiField)
        {
            var normalizedField = apiField
                .Trim()
                .ToLowerInvariant();

            var lastDotIndex = normalizedField.LastIndexOf('.');

            if (lastDotIndex >= 0)
                normalizedField = normalizedField[(lastDotIndex + 1)..];

            return normalizedField switch
            {
                "fullname" => nameof(RegisterViewModel.FullName),
                "email" => nameof(RegisterViewModel.Email),
                "password" => nameof(RegisterViewModel.Password),
                "confirmpassword" => nameof(RegisterViewModel.ConfirmPassword),
                _ => string.Empty
            };
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);
            TempData.Remove("AccountSuccess");

            return RedirectToAction("Index", "Home");
        }

        [Authorize]
        [HttpGet]
        public IActionResult Profile()
        {
            return View();
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeFullName(string fullName, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length is < 2 or > 100)
            { TempData["ProfileError"] = "Họ tên phải từ 2 đến 100 ký tự."; return RedirectToAction(nameof(Profile)); }
            try
            {
                var result = await _apiService.SendAsync(HttpMethod.Put, "api/MyProfile/name", new { FullName = fullName.Trim() }, ct);
                if (!result.IsSuccess) TempData["ProfileError"] = "Không cập nhật được họ tên.";
                else
                {
                    var identity = new ClaimsIdentity(User.Identity);
                    var oldName = identity.FindFirst(ClaimTypes.Name);
                    if (oldName != null) identity.RemoveClaim(oldName);
                    identity.AddClaim(new Claim(ClaimTypes.Name, fullName.Trim()));
                    var principal = new ClaimsPrincipal(identity);
                    var auth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, auth.Properties);
                    TempData["ProfileSuccess"] = "Đã cập nhật họ tên.";
                }
            }
            catch { TempData["ProfileError"] = "Không kết nối được API."; }
            return RedirectToAction(nameof(Profile));
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(newPassword) || newPassword != confirmPassword)
            { TempData["ProfileError"] = "Mật khẩu xác nhận không khớp."; return RedirectToAction(nameof(Profile)); }
            try
            {
                var result = await _apiService.SendAsync(HttpMethod.Put, "api/MyProfile/password", new { CurrentPassword = currentPassword, NewPassword = newPassword }, ct);
                if (!result.IsSuccess) TempData["ProfileError"] = "Đổi mật khẩu thất bại. Kiểm tra mật khẩu hiện tại và độ mạnh mật khẩu mới.";
                else
                {
                    await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    TempData["AccountSuccess"] = "Đổi mật khẩu thành công. Vui lòng đăng nhập lại.";
                    return RedirectToAction(nameof(Login));
                }
            }
            catch { TempData["ProfileError"] = "Không kết nối được API."; }
            return RedirectToAction(nameof(Profile));
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult AccessDenied()
        {
            return View();
        }

        private static string? ReadMessage(string responseText)
        {
            if (string.IsNullOrWhiteSpace(responseText))
                return null;

            try
            {
                using var json = JsonDocument.Parse(responseText);
                var root = json.RootElement;

                if (root.TryGetProperty("message", out var message)
                    && message.ValueKind == JsonValueKind.String)
                {
                    return message.GetString();
                }

                if (root.TryGetProperty("title", out var title)
                    && title.ValueKind == JsonValueKind.String)
                {
                    return title.GetString();
                }
            }
            catch (JsonException)
            {

            }

            return null;
        }
        [AllowAnonymous]
        [HttpGet]
        public IActionResult VerifyEmailOtp(string? email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return RedirectToAction(nameof(Login));

            return View(new VerifyOtpViewModel
            {
                Email = email.Trim(),
                Purpose = "VerifyEmail",
                OtpExpiresInSeconds = 300,
                ResendAfterSeconds = 60
            });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyEmailOtp(
            VerifyOtpViewModel model,
            CancellationToken cancellationToken)
        {
            model.Purpose = "VerifyEmail";

            if (!ModelState.IsValid)
                return View(model);

            try
            {
                using var response = await _apiService.VerifyEmailOtpAsync(
                    model.Email,
                    model.Otp,
                    cancellationToken);

                var responseText = await response.Content.ReadAsStringAsync(
                    cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        ReadMessage(responseText)
                        ?? "Xác minh OTP không thành công.");

                    return View(model);
                }

                TempData["AccountSuccess"] =
                    ReadMessage(responseText)
                    ?? "Xác minh email thành công. Bạn có thể đăng nhập.";

                return RedirectToAction(nameof(Login));
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể kết nối đến máy chủ. Vui lòng thử lại.");

                return View(model);
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Máy chủ phản hồi quá lâu. Vui lòng thử lại.");

                return View(model);
            }
        }
        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendEmailOtp(
    string email,
    CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                TempData["OtpError"] = "Vui lòng nhập email.";
                return RedirectToAction(nameof(Register));
            }

            try
            {
                using var response = await _apiService.ResendEmailOtpAsync(
                    email, cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                TempData[response.IsSuccessStatusCode ? "OtpSuccess" : "OtpError"] =
                    ReadMessage(body) ??
                    (response.IsSuccessStatusCode
                        ? "Mã OTP mới đã được gửi."
                        : "Không thể gửi lại OTP.");

                return RedirectToAction(nameof(VerifyEmailOtp), new { email });
            }
            catch (HttpRequestException)
            {
                TempData["OtpError"] = "Không thể kết nối đến máy chủ.";
                return RedirectToAction(nameof(VerifyEmailOtp), new { email });
            }
        }
        [AllowAnonymous]
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View(new ForgotPasswordViewModel());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(
            ForgotPasswordViewModel model,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                using var response = await _apiService.ForgotPasswordAsync(
                    model.Email, cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        ReadMessage(body) ?? "Không thể gửi OTP đặt lại mật khẩu.");

                    return View(model);
                }

                TempData["OtpSuccess"] =
                    ReadMessage(body) ?? "Mã OTP đã được gửi đến email.";

                return RedirectToAction(
                    nameof(VerifyResetPasswordOtp),
                    new { email = model.Email.Trim() });
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty, "Không thể kết nối đến máy chủ. Vui lòng thử lại.");

                return View(model);
            }
        }
        [AllowAnonymous]
        [HttpGet]
        public IActionResult VerifyResetPasswordOtp(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return RedirectToAction(nameof(ForgotPassword));

            return View(new VerifyOtpViewModel
            {
                Email = email.Trim(),
                OtpExpiresInSeconds = 300,
                ResendAfterSeconds = 60
            });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyResetPasswordOtp(
            VerifyOtpViewModel model,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                using var response = await _apiService.VerifyResetPasswordOtpAsync(
                    model.Email, model.Otp, cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        ReadMessage(body) ?? "Mã OTP không hợp lệ hoặc đã hết hạn.");

                    return View(model);
                }

                using var json = JsonDocument.Parse(body);

                if (!json.RootElement.TryGetProperty("resetToken", out var tokenElement)
                    || string.IsNullOrWhiteSpace(tokenElement.GetString()))
                {
                    ModelState.AddModelError(
                        string.Empty, "Máy chủ không trả về token đặt lại mật khẩu.");

                    return View(model);
                }

                var resetToken = tokenElement.GetString()!;

                return View("ResetPassword", new ResetPasswordViewModel
                {
                    Email = model.Email.Trim(),
                    ResetToken = resetToken
                });
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty, "Không thể kết nối đến máy chủ. Vui lòng thử lại.");

                return View(model);
            }
            catch (JsonException)
            {
                ModelState.AddModelError(
                    string.Empty, "Phản hồi từ máy chủ không hợp lệ.");

                return View(model);
            }
        }
        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendResetPasswordOtp(
    string email,
    CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                TempData["OtpError"] = "Vui lòng nhập email.";
                return RedirectToAction(nameof(ForgotPassword));
            }

            try
            {
                using var response = await _apiService.ResendResetPasswordOtpAsync(
                    email, cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                TempData[response.IsSuccessStatusCode ? "OtpSuccess" : "OtpError"] =
                    ReadMessage(body) ??
                    (response.IsSuccessStatusCode
                        ? "Mã OTP mới đã được gửi."
                        : "Không thể gửi lại OTP.");

                return RedirectToAction(nameof(VerifyResetPasswordOtp), new { email });
            }
            catch (HttpRequestException)
            {
                TempData["OtpError"] = "Không thể kết nối đến máy chủ.";
                return RedirectToAction(nameof(VerifyResetPasswordOtp), new { email });
            }
        }
        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(
    ResetPasswordViewModel model,
    CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                using var response = await _apiService.ResetPasswordAsync(
    model.Email,
    model.ResetToken,
    model.NewPassword,
    model.ConfirmPassword,
    cancellationToken);

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        ReadMessage(body) ?? "Không thể đặt lại mật khẩu.");

                    return View(model);
                }

                TempData["AccountSuccess"] =
                    ReadMessage(body) ?? "Đặt lại mật khẩu thành công. Hãy đăng nhập.";

                return RedirectToAction(nameof(Login));
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty, "Không thể kết nối đến máy chủ. Vui lòng thử lại.");

                return View(model);
            }
        }
    }
}