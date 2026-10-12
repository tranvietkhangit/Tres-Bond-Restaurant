using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using API_Restaurant.Models;
using API_Restaurant.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private const string VerifyEmailPurpose = "VerifyEmail";
        private const string ResetPasswordPurpose = "ResetPassword";

        private static readonly TimeSpan OtpLifetime =
            TimeSpan.FromMinutes(5);

        private static readonly TimeSpan OtpResendDelay =
            TimeSpan.FromSeconds(60);

        private const int MaxOtpAttempts = 5;
        private const int MaxOtpSendsPerDay = 10;

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;
        private readonly EmailService _emailService;
        private readonly ILogger<AuthController> _logger;

        public AuthController(
            UserManager<ApplicationUser> userManager,
            IConfiguration configuration,
            EmailService emailService,
            ILogger<AuthController> logger)
        {
            _userManager = userManager;
            _configuration = configuration;
            _emailService = emailService;
            _logger = logger;
        }

        // POST: api/Auth/Register
        [HttpPost("Register")]
        public async Task<IActionResult> Register(
            [FromBody] RegisterRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new { message = "Vui lòng nhập email." });
            }

            if (string.IsNullOrWhiteSpace(request.FullName))
            {
                return BadRequest(new { message = "Vui lòng nhập họ tên." });
            }

            if (string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new { message = "Vui lòng nhập mật khẩu." });
            }

            var email = request.Email.Trim();

            if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute()
                    .IsValid(email))
            {
                return BadRequest(new { message = "Email không đúng định dạng." });
            }

            var existingUser = await _userManager.FindByEmailAsync(email);

            if (existingUser != null)
            {
                // Không tự động cấp lại quyền hoặc thay đổi tài khoản đã có.
                return Conflict(new
                {
                    message = "Email này đã được đăng ký."
                });
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = request.FullName.Trim(),
                EmailConfirmed = false
            };

            var result = await _userManager.CreateAsync(
                user,
                request.Password);

            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    message = "Đăng ký tài khoản thất bại.",
                    errors = result.Errors.Select(e => new
                    {
                        code = e.Code,
                        field = "Password",
                        description = TranslateIdentityError(e.Code)
                    })
                });
            }

            var roleResult = await _userManager.AddToRoleAsync(
                user,
                "Customer");

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);

                return StatusCode(500, new
                {
                    message = "Không thể gán vai trò Customer."
                });
            }

            var sendResult = await CreateAndSendOtpAsync(
                user,
                VerifyEmailPurpose);

            if (!sendResult.Success)
            {
                // Giữ tài khoản chưa xác minh để người dùng có thể
                // yêu cầu gửi lại OTP sau khi email được cấu hình.
                return StatusCode(503, new
                {
                    message = "Tài khoản đã được tạo nhưng chưa gửi được OTP. " +
                              "Vui lòng thử gửi lại mã sau.",
                    userId = user.Id,
                    email = user.Email
                });
            }

            return Ok(new
            {
                message = "Đăng ký thành công. Vui lòng kiểm tra email để lấy OTP.",
                email = user.Email,
                otpExpiresInSeconds = (int)OtpLifetime.TotalSeconds,
                resendAfterSeconds = (int)OtpResendDelay.TotalSeconds
            });
        }

        // POST: api/Auth/VerifyEmailOtp
        [HttpPost("VerifyEmailOtp")]
        public async Task<IActionResult> VerifyEmailOtp(
            [FromBody] VerifyOtpRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.Otp))
            {
                return BadRequest(new
                {
                    message = "Vui lòng nhập email và mã OTP."
                });
            }

            var user = await _userManager.FindByEmailAsync(
                request.Email.Trim());

            if (user == null)
            {
                return BadRequest(new
                {
                    message = "OTP không hợp lệ hoặc đã hết hạn."
                });
            }

            if (user.EmailConfirmed)
            {
                return Ok(new { message = "Email đã được xác minh." });
            }

            var validation = ValidateOtp(user, VerifyEmailPurpose, request.Otp);

            if (!validation.Success)
            {
                await _userManager.UpdateAsync(user);

                return BadRequest(new { message = validation.Message });
            }

            user.EmailConfirmed = true;
            ClearOtp(user);

            var updateResult = await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                return StatusCode(500, new
                {
                    message = "Không thể cập nhật trạng thái xác minh email."
                });
            }

            return Ok(new
            {
                message = "Xác minh email thành công. Bạn có thể đăng nhập."
            });
        }

        // POST: api/Auth/ResendEmailOtp
        [HttpPost("ResendEmailOtp")]
        public async Task<IActionResult> ResendEmailOtp(
            [FromBody] ResendOtpRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new { message = "Vui lòng nhập email." });
            }

            var user = await _userManager.FindByEmailAsync(
                request.Email.Trim());

            if (user == null || user.EmailConfirmed)
            {
                // Trả thông báo chung để tránh tiết lộ trạng thái tài khoản.
                return Ok(new
                {
                    message = "Nếu tài khoản cần xác minh, hướng dẫn sẽ được gửi qua email."
                });
            }

            var result = await CreateAndSendOtpAsync(
                user,
                VerifyEmailPurpose);

            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new
                {
                    message = result.Message
                });
            }

            return Ok(new
            {
                message = "Đã gửi OTP xác minh email.",
                otpExpiresInSeconds = (int)OtpLifetime.TotalSeconds,
                resendAfterSeconds = (int)OtpResendDelay.TotalSeconds
            });
        }

        // POST: api/Auth/Login
        [HttpPost("Login")]
        public async Task<IActionResult> Login(
            [FromBody] LoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrEmpty(request.Password))
            {
                return BadRequest(new
                {
                    message = "Vui lòng nhập email và mật khẩu."
                });
            }

            var email = request.Email.Trim();
            var user = await _userManager.FindByEmailAsync(email);

            if (user == null)
            {
                return Unauthorized(new
                {
                    message = "Email hoặc mật khẩu không chính xác."
                });
            }

            if (await _userManager.IsLockedOutAsync(user))
            {
                return StatusCode(423, new
                {
                    message = "Tài khoản đang bị khóa tạm thời. Vui lòng thử lại sau."
                });
            }

            var passwordValid = await _userManager.CheckPasswordAsync(
                user,
                request.Password);

            if (!passwordValid)
            {
                await _userManager.AccessFailedAsync(user);

                if (await _userManager.IsLockedOutAsync(user))
                {
                    return StatusCode(423, new
                    {
                        message = "Bạn đã nhập sai mật khẩu quá số lần cho phép. " +
                                  "Tài khoản bị khóa trong 5 phút."
                    });
                }

                return Unauthorized(new
                {
                    message = "Email hoặc mật khẩu không chính xác."
                });
            }

            await _userManager.ResetAccessFailedCountAsync(user);

            if (!user.EmailConfirmed)
            {
                var otpResult = await CreateAndSendOtpAsync(
                    user,
                    VerifyEmailPurpose);

                if (!otpResult.Success)
                {
                    return StatusCode(otpResult.StatusCode, new
                    {
                        code = "EMAIL_NOT_VERIFIED",
                        message = otpResult.Message
                    });
                }

                return StatusCode(403, new
                {
                    code = "EMAIL_NOT_VERIFIED",
                    message = "Email chưa được xác minh. Một mã OTP đã được gửi đến email của bạn.",
                    email = user.Email,
                    otpExpiresInSeconds = (int)OtpLifetime.TotalSeconds
                });
            }

            return await CreateJwtResponseAsync(user, email);
        }

        // POST: api/Auth/ForgotPassword
        [HttpPost("ForgotPassword")]
        public async Task<IActionResult> ForgotPassword(
    [FromBody] ForgotPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Vui lòng nhập email."
                });
            }

            var email = request.Email.Trim();

            var user = await _userManager.FindByEmailAsync(email);

            if (user == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "Email không tồn tại trong hệ thống."
                });
            }

            if (!user.EmailConfirmed)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Email chưa được xác minh. Vui lòng xác minh email trước."
                });
            }
            var result = await CreateAndSendOtpAsync(
                user,
                ResetPasswordPurpose);

            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new
                {
                    success = false,
                    message = result.Message
                });
            }

            return Ok(new
            {
                success = true,
                message = "Mã OTP đã được gửi đến email của bạn.",
                email = user.Email,
                otpExpiresInSeconds = (int)OtpLifetime.TotalSeconds,
                resendAfterSeconds = (int)OtpResendDelay.TotalSeconds
            });
        }

        // POST: api/Auth/VerifyResetPasswordOtp
        [HttpPost("VerifyResetPasswordOtp")]
        public async Task<IActionResult> VerifyResetPasswordOtp(
            [FromBody] VerifyOtpRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.Otp))
            {
                return BadRequest(new
                {
                    message = "Vui lòng nhập email và mã OTP."
                });
            }

            var user = await _userManager.FindByEmailAsync(
                request.Email.Trim());

            if (user == null || !user.EmailConfirmed)
            {
                return BadRequest(new
                {
                    message = "OTP không hợp lệ hoặc đã hết hạn."
                });
            }

            var validation = ValidateOtp(
                user,
                ResetPasswordPurpose,
                request.Otp);

            if (!validation.Success)
            {
                await _userManager.UpdateAsync(user);

                return BadRequest(new { message = validation.Message });
            }

            // OTP đã được kiểm tra. Xóa OTP trước khi phát token reset.
            ClearOtp(user);

            var updateResult = await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                return StatusCode(500, new
                {
                    message = "Không thể xác minh OTP."
                });
            }

            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);

            return Ok(new
            {
                message = "Xác minh OTP thành công. Bạn có thể đặt mật khẩu mới.",
                email = user.Email,
                resetToken
            });
        }

        // POST: api/Auth/ResendResetPasswordOtp
        [HttpPost("ResendResetPasswordOtp")]
        public async Task<IActionResult> ResendResetPasswordOtp(
            [FromBody] ResendOtpRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new { message = "Vui lòng nhập email." });
            }

            var user = await _userManager.FindByEmailAsync(
                request.Email.Trim());

            if (user == null || !user.EmailConfirmed)
            {
                return Ok(new
                {
                    message = "Nếu email thuộc tài khoản hợp lệ đã xác minh, " +
                              "mã OTP sẽ được gửi đến email đó."
                });
            }

            var result = await CreateAndSendOtpAsync(
                user,
                ResetPasswordPurpose);

            if (!result.Success)
            {
                return StatusCode(result.StatusCode, new
                {
                    message = result.Message
                });
            }

            return Ok(new
            {
                message = "Đã gửi OTP nếu tài khoản đủ điều kiện.",
                otpExpiresInSeconds = (int)OtpLifetime.TotalSeconds,
                resendAfterSeconds = (int)OtpResendDelay.TotalSeconds
            });
        }

        // POST: api/Auth/ResetPassword
        [HttpPost("ResetPassword")]
        public async Task<IActionResult> ResetPassword(
            [FromBody] ResetPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.ResetToken) ||
                string.IsNullOrWhiteSpace(request.NewPassword))
            {
                return BadRequest(new
                {
                    message = "Vui lòng nhập đầy đủ thông tin."
                });
            }

            if (request.NewPassword != request.ConfirmPassword)
            {
                return BadRequest(new
                {
                    message = "Mật khẩu xác nhận không khớp."
                });
            }

            var user = await _userManager.FindByEmailAsync(
                request.Email.Trim());

            if (user == null || !user.EmailConfirmed)
            {
                return BadRequest(new
                {
                    message = "Yêu cầu đặt lại mật khẩu không hợp lệ hoặc đã hết hạn."
                });
            }

            var result = await _userManager.ResetPasswordAsync(
                user,
                request.ResetToken,
                request.NewPassword);

            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    message = "Không thể đặt mật khẩu mới.",
                    errors = result.Errors.Select(e => new
                    {
                        code = e.Code,
                        description = TranslateIdentityError(e.Code)
                    })
                });
            }

            await _userManager.ResetAccessFailedCountAsync(user);

            return Ok(new
            {
                message = "Đặt lại mật khẩu thành công. Vui lòng đăng nhập lại."
            });
        }

        private async Task<OtpSendResult> CreateAndSendOtpAsync(
            ApplicationUser user,
            string purpose)
        {
            var now = DateTime.UtcNow;
            var today = now.Date;

            if (user.OtpDailyCountDateUtc != today)
            {
                user.OtpDailyCountDateUtc = today;
                user.OtpDailySendCount = 0;
            }

            if (user.OtpDailySendCount >= MaxOtpSendsPerDay)
            {
                return new OtpSendResult(
                    false,
                    429,
                    "Bạn đã yêu cầu quá nhiều mã OTP hôm nay. Vui lòng thử lại ngày mai.");
            }

            if (user.OtpLastSentAtUtc.HasValue)
            {
                var elapsed = now - user.OtpLastSentAtUtc.Value;

                if (elapsed < OtpResendDelay)
                {
                    var remaining = (int)Math.Ceiling(
                        (OtpResendDelay - elapsed).TotalSeconds);

                    return new OtpSendResult(
                        false,
                        429,
                        $"Vui lòng chờ {remaining} giây trước khi yêu cầu OTP mới.");
                }
            }

            var otp = RandomNumberGenerator.GetInt32(0, 1_000_000)
                .ToString("D6");

            user.OtpHash = HashOtp(user.Id, purpose, otp);
            user.OtpPurpose = purpose;
            user.OtpExpiresAtUtc = now.Add(OtpLifetime);
            user.OtpLastSentAtUtc = now;
            user.OtpFailedAttempts = 0;
            user.OtpDailyCountDateUtc = today;
            user.OtpDailySendCount++;

            var updateResult = await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                return new OtpSendResult(
                    false,
                    500,
                    "Không thể tạo mã OTP. Vui lòng thử lại.");
            }

            try
            {
                await _emailService.SendOtpEmailAsync(
                    user.Email!,
                    otp,
                    purpose);

                return new OtpSendResult(true, 200, "Đã gửi OTP.");
            }
            catch (Exception)
            {
                // Không ghi OTP vào log. Cho phép yêu cầu gửi lại sau 60 giây.
                return new OtpSendResult(
                    false,
                    503,
                    "Chưa gửi được email OTP. Vui lòng thử lại sau.");
            }
        }

        private OtpValidationResult ValidateOtp(
            ApplicationUser user,
            string expectedPurpose,
            string suppliedOtp)
        {
            if (user.OtpFailedAttempts >= MaxOtpAttempts)
            {
                ClearOtp(user);

                return new OtpValidationResult(
                    false,
                    "Bạn đã nhập sai OTP quá số lần cho phép. Hãy yêu cầu mã mới.");
            }

            if (string.IsNullOrWhiteSpace(user.OtpHash) ||
                user.OtpPurpose != expectedPurpose ||
                !user.OtpExpiresAtUtc.HasValue ||
                user.OtpExpiresAtUtc.Value <= DateTime.UtcNow)
            {
                ClearOtp(user);

                return new OtpValidationResult(
                    false,
                    "OTP không hợp lệ hoặc đã hết hạn. Vui lòng yêu cầu mã mới.");
            }

            var expectedHash = user.OtpHash;
            var suppliedHash = HashOtp(user.Id, expectedPurpose, suppliedOtp);

            var expectedBytes = Convert.FromHexString(expectedHash);
            var suppliedBytes = Convert.FromHexString(suppliedHash);

            if (!CryptographicOperations.FixedTimeEquals(
                    expectedBytes,
                    suppliedBytes))
            {
                user.OtpFailedAttempts++;

                if (user.OtpFailedAttempts >= MaxOtpAttempts)
                {
                    ClearOtp(user);
                    return new OtpValidationResult(
                        false,
                        "Bạn đã nhập sai OTP quá số lần cho phép. Hãy yêu cầu mã mới.");
                }

                return new OtpValidationResult(
                    false,
                    $"OTP không chính xác. Bạn còn {MaxOtpAttempts - user.OtpFailedAttempts} lần thử.");
            }

            return new OtpValidationResult(true, "OTP hợp lệ.");
        }

        private static string HashOtp(
            string userId,
            string purpose,
            string otp)
        {
            var input = $"{userId}:{purpose}:{otp}";
            return Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(input)));
        }

        private static void ClearOtp(ApplicationUser user)
        {
            user.OtpHash = null;
            user.OtpPurpose = null;
            user.OtpExpiresAtUtc = null;
            user.OtpFailedAttempts = 0;
        }

        private async Task<IActionResult> CreateJwtResponseAsync(
            ApplicationUser user,
            string email)
        {
            var roles = await _userManager.GetRolesAsync(user);
            var jwtSettings = _configuration.GetSection("Jwt");
            var secretKey = jwtSettings["SecretKey"];

            if (string.IsNullOrWhiteSpace(secretKey))
            {
                return StatusCode(500, new
                {
                    message = "Chưa cấu hình khóa JWT."
                });
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email ?? email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(secretKey));

            var credentials = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            var expiresAt = DateTime.UtcNow.AddHours(2);

            var token = new JwtSecurityToken(
                issuer: jwtSettings["Issuer"],
                audience: jwtSettings["Audience"],
                claims: claims,
                expires: expiresAt,
                signingCredentials: credentials);

            var tokenString = new JwtSecurityTokenHandler()
                .WriteToken(token);

            return Ok(new
            {
                message = "Đăng nhập thành công.",
                accessToken = tokenString,
                tokenType = "Bearer",
                expiresAt,
                user = new
                {
                    id = user.Id,
                    fullName = user.FullName,
                    email = user.Email,
                    roles
                }
            });
        }

        private static string TranslateIdentityError(string code)
        {
            return code switch
            {
                "PasswordTooShort" =>
                    "Mật khẩu phải có ít nhất 8 ký tự.",

                "PasswordRequiresNonAlphanumeric" =>
                    "Mật khẩu phải có ít nhất một ký tự đặc biệt.",

                "PasswordRequiresDigit" =>
                    "Mật khẩu phải có ít nhất một chữ số.",

                "PasswordRequiresUpper" =>
                    "Mật khẩu phải có ít nhất một chữ cái viết hoa.",

                "PasswordRequiresLower" =>
                    "Mật khẩu phải có ít nhất một chữ cái viết thường.",

                "DuplicateUserName" =>
                    "Tên đăng nhập này đã được sử dụng.",

                "DuplicateEmail" =>
                    "Email này đã được đăng ký.",

                "InvalidEmail" =>
                    "Email không đúng định dạng.",

                "InvalidUserName" =>
                    "Tên đăng nhập không hợp lệ.",

                _ =>
                    "Thông tin chưa hợp lệ. Vui lòng kiểm tra lại."
            };
        }

        private sealed record OtpSendResult(
            bool Success,
            int StatusCode,
            string Message);

        private sealed record OtpValidationResult(
            bool Success,
            string Message);
    }

    public class VerifyOtpRequest
    {
        public string Email { get; set; } = string.Empty;
        public string Otp { get; set; } = string.Empty;
    }

    public class ResendOtpRequest
    {
        public string Email { get; set; } = string.Empty;
    }

    public class ForgotPasswordRequest
    {
        public string Email { get; set; } = string.Empty;
    }

    public class ResetPasswordRequest
    {
        public string Email { get; set; } = string.Empty;
        public string ResetToken { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
