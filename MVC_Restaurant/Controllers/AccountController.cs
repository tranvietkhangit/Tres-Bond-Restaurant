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

                    ModelState.AddModelError(
                        string.Empty,
                        string.IsNullOrWhiteSpace(message)
                            ? "Đăng nhập không thành công. Vui lòng thử lại."
                            : message);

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

                TempData["RegisterSuccess"] =
                    "Tài khoản đã được tạo. Bạn có thể đăng nhập ngay.";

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

            return RedirectToAction("Index", "Home");
        }

        [Authorize]
        [HttpGet]
        public IActionResult Profile()
        {
            return View();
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
    }
}