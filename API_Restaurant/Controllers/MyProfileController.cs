using System.Security.Claims;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace API_Restaurant.Controllers;

[ApiController]
[Route("api/MyProfile")]
[Authorize]
public class MyProfileController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _users;
    public MyProfileController(UserManager<ApplicationUser> users) => _users = users;
    private Task<ApplicationUser?> CurrentUser() =>
        _users.FindByIdAsync(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "");

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var user = await CurrentUser();
        return user == null ? Unauthorized() : Ok(new { user.FullName, user.Email });
    }

    public sealed class NameRequest { public string FullName { get; set; } = ""; }
    [HttpPut("name")]
    public async Task<IActionResult> ChangeName([FromBody] NameRequest request)
    {
        var user = await CurrentUser();
        if (user == null) return Unauthorized();
        var name = request.FullName?.Trim() ?? "";
        if (name.Length < 2 || name.Length > 100)
            return BadRequest(new { message = "Họ tên phải từ 2 đến 100 ký tự." });
        user.FullName = name;
        var result = await _users.UpdateAsync(user);
        return result.Succeeded ? Ok(new { message = "Đã cập nhật họ tên.", fullName = name })
            : BadRequest(new { message = "Không cập nhật được họ tên." });
    }

    public sealed class PasswordRequest
    {
        public string CurrentPassword { get; set; } = "";
        public string NewPassword { get; set; } = "";
    }
    [HttpPut("password")]
    public async Task<IActionResult> ChangePassword([FromBody] PasswordRequest request)
    {
        var user = await CurrentUser();
        if (user == null) return Unauthorized();
        if (string.IsNullOrEmpty(request.CurrentPassword) || string.IsNullOrEmpty(request.NewPassword))
            return BadRequest(new { message = "Nhập đầy đủ mật khẩu hiện tại và mật khẩu mới." });
        var result = await _users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        return result.Succeeded ? Ok(new { message = "Đổi mật khẩu thành công. Vui lòng đăng nhập lại." })
            : BadRequest(new { message = string.Join(" ", result.Errors.Select(e => e.Description)) });
    }
}
