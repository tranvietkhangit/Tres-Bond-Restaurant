using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;

        public AuthController(
            UserManager<ApplicationUser> userManager,
            IConfiguration configuration)
        {
            _userManager = userManager;
            _configuration = configuration;
        }

        // POST: api/Auth/Register
        [HttpPost("Register")]
        public async Task<IActionResult> Register(
            RegisterRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new
                {
                    message = "Vui lòng nhập email"
                });
            }

            var email = request.Email.Trim();

            var existingUser = await _userManager.FindByEmailAsync(email);

            if (existingUser != null)
            {
                return Conflict(new
                {
                    message = "Email này đã được đăng ký"
                });
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = request.FullName.Trim(),
                EmailConfirmed = false
            };

            var result = await _userManager
                .CreateAsync(user, request.Password);

            if (!result.Succeeded)
            {
                var errors = result.Errors.Select(e => new
                {
                    code = e.Code,
                    field = "Password",
                    description = TranslateIdentityError(e.Code)
                });

                return BadRequest(new
                {
                    message = "Đăng ký tài khoản thất bại.",
                    errors
                });
            }
            var roleResult = await _userManager.AddToRoleAsync(user, "Customer");

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);

                return StatusCode(500, new
                {
                    message = "Không thể gán vai trò Customer"
                });
            }
            return Ok(new
            {
                message = "Đăng ký tài khoản thành công",
                userId = user.Id,
                fullName = user.FullName,
                email = user.Email
            });
        }
        [HttpPost("Login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            var email = request.Email.Trim();

            var user = await _userManager.FindByEmailAsync(email);

            if (user == null)
            {
                return Unauthorized(new
                {
                    message = "Email hoặc mật khẩu không chính xác"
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
                user, request.Password);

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
                    message = "Email hoặc mật khẩu không chính xác"
                });
            }
            await _userManager.ResetAccessFailedCountAsync(user);

            var roles = await _userManager.GetRolesAsync(user);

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

            var jwtSettings = _configuration.GetSection("Jwt");

            var secretKey = jwtSettings["SecretKey"];

            if (string.IsNullOrWhiteSpace(secretKey))
            {
                return StatusCode(500, new
                {
                    message = "Chưa cấu hình khóa JWT"
                });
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
                signingCredentials: credentials
            );

            var tokenString = new JwtSecurityTokenHandler()
                .WriteToken(token);

            return Ok(new
            {
                message = "Đăng nhập thành công",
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
                    "Thông tin đăng ký chưa hợp lệ. Vui lòng kiểm tra lại."
            };
        }
    }

}
