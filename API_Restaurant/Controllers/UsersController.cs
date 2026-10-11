
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class UsersController : ControllerBase
    {
        private static readonly string[] AllowedRoles =
        {
            "Admin",
            "Receptionist",
            "Customer"
        };

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        public UsersController(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager)
        {
            _userManager = userManager;
            _roleManager = roleManager;
        }

        // GET: api/Users
        [HttpGet]
        public async Task<IActionResult> GetUsers(
            [FromQuery] string? keyword = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            if (page < 1 || pageSize < 1 || pageSize > 100)
            {
                return BadRequest(new
                {
                    message = "page phải từ 1; pageSize phải từ 1 đến 100"
                });
            }

            var query = _userManager.Users.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var search = keyword.Trim();

                query = query.Where(u =>
                    u.FullName.Contains(search) ||
                    (u.Email != null && u.Email.Contains(search)));
            }

            var totalUsers = await query.CountAsync();

            var users = await query
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.Email)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var result = new List<object>();

            foreach (var user in users)
            {
                var roles = await _userManager.GetRolesAsync(user);

                result.Add(new
                {
                    user.Id,
                    user.FullName,
                    user.Email,
                    user.PhoneNumber,
                    user.EmailConfirmed,
                    user.LockoutEnabled,
                    user.LockoutEnd,
                    user.AccessFailedCount,
                    IsLockedOut = await _userManager.IsLockedOutAsync(user),
                    Roles = roles
                });
            }

            return Ok(new
            {
                page,
                pageSize,
                totalUsers,
                totalPages = (int)Math.Ceiling(
                    totalUsers / (double)pageSize),
                users = result
            });
        }

        // GET: api/Users/{id}
        [HttpGet("{id}")]
        public async Task<IActionResult> GetUser(string id)
        {
            var user = await _userManager.FindByIdAsync(id);

            if (user == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy tài khoản"
                });
            }

            var roles = await _userManager.GetRolesAsync(user);

            return Ok(new
            {
                user.Id,
                user.FullName,
                user.Email,
                user.PhoneNumber,
                user.EmailConfirmed,
                user.LockoutEnabled,
                user.LockoutEnd,
                user.AccessFailedCount,
                IsLockedOut = await _userManager.IsLockedOutAsync(user),
                Roles = roles
            });
        }

        // PUT: api/Users/{id}/role
        [HttpPut("{id}/role")]
        public async Task<IActionResult> UpdateRole(
            string id,
            [FromBody] UpdateUserRoleRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Role))
            {
                return BadRequest(new
                {
                    message = "Vui lòng chọn vai trò"
                });
            }

            var requestedRole = AllowedRoles.FirstOrDefault(
                r => string.Equals(
                    r,
                    request.Role.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (requestedRole == null)
            {
                return BadRequest(new
                {
                    message = "Vai trò không hợp lệ",
                    allowedRoles = AllowedRoles
                });
            }

            if (!await _roleManager.RoleExistsAsync(requestedRole))
            {
                return BadRequest(new
                {
                    message = "Vai trò chưa tồn tại trong hệ thống"
                });
            }

            var user = await _userManager.FindByIdAsync(id);

            if (user == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy tài khoản"
                });
            }

            var currentUserId = _userManager.GetUserId(User);
            var currentRoles = await _userManager.GetRolesAsync(user);

            // Không cho Admin tự thay đổi vai trò của chính mình.
            if (user.Id == currentUserId)
            {
                return BadRequest(new
                {
                    message = "Bạn không thể tự thay đổi vai trò của mình"
                });
            }

            // Không cho phép hạ quyền Admin cuối cùng.
            if (currentRoles.Contains("Admin") &&
                requestedRole != "Admin")
            {
                var adminCount = await _userManager.GetUsersInRoleAsync("Admin");

                if (adminCount.Count <= 1)
                {
                    return BadRequest(new
                    {
                        message = "Không thể hạ quyền Admin cuối cùng"
                    });
                }
            }

            if (currentRoles.Count == 1 &&
                currentRoles[0] == requestedRole)
            {
                return Ok(new
                {
                    message = "Tài khoản đã có vai trò này",
                    userId = user.Id,
                    role = requestedRole
                });
            }

            var removeResult = await _userManager.RemoveFromRolesAsync(
                user,
                currentRoles);

            if (!removeResult.Succeeded)
            {
                return BadRequest(new
                {
                    message = "Không thể gỡ vai trò hiện tại",
                    errors = removeResult.Errors.Select(e => e.Description)
                });
            }

            var addResult = await _userManager.AddToRoleAsync(
                user,
                requestedRole);

            if (!addResult.Succeeded)
            {
                // Cố gắng khôi phục vai trò cũ nếu gán vai trò mới thất bại.
                if (currentRoles.Count > 0)
                {
                    await _userManager.AddToRolesAsync(user, currentRoles);
                }

                return BadRequest(new
                {
                    message = "Không thể gán vai trò mới",
                    errors = addResult.Errors.Select(e => e.Description)
                });
            }

            return Ok(new
            {
                message = "Cập nhật vai trò thành công",
                userId = user.Id,
                role = requestedRole
            });
        }
    }
    public class UpdateUserRoleRequest
    {
        public string Role { get; set; } = string.Empty;
    }
}
