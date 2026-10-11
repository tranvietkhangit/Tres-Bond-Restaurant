
using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class RestaurantClosuresController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public RestaurantClosuresController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/RestaurantClosures
        [HttpGet]
        public async Task<IActionResult> GetClosures()
        {
            var closures = await _context.RestaurantClosures
                .AsNoTracking()
                .OrderBy(c => c.ClosureDate)
                .ToListAsync();

            return Ok(closures);
        }

        // GET: api/RestaurantClosures/5
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetClosure(int id)
        {
            var closure = await _context.RestaurantClosures
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == id);

            if (closure == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy ngày nghỉ"
                });
            }

            return Ok(closure);
        }
        // POST: api/RestaurantClosures
        [HttpPost]
        public async Task<IActionResult> CreateClosure(
            [FromBody] CreateRestaurantClosureRequest request)
        {
            if (request.ClosureDate == default)
            {
                return BadRequest(new
                {
                    message = "Vui lòng chọn ngày nghỉ hợp lệ"
                });
            }

            if (request.Reason?.Length > 250)
            {
                return BadRequest(new
                {
                    message = "Lý do nghỉ không được vượt quá 250 ký tự"
                });
            }

            var exists = await _context.RestaurantClosures
                .AnyAsync(c => c.ClosureDate == request.ClosureDate);

            if (exists)
            {
                return Conflict(new
                {
                    message = "Ngày này đã được thiết lập là ngày nghỉ"
                });
            }

            var closure = new RestaurantClosure
            {
                ClosureDate = request.ClosureDate,
                Reason = string.IsNullOrWhiteSpace(request.Reason)
                    ? null
                    : request.Reason.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            _context.RestaurantClosures.Add(closure);
            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetClosure),
                new { id = closure.Id },
                new
                {
                    message = "Thêm ngày nghỉ thành công",
                    closure
                });
        }

        // DELETE: api/RestaurantClosures/5
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteClosure(int id)
        {
            var closure = await _context.RestaurantClosures
                .FirstOrDefaultAsync(c => c.Id == id);

            if (closure == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy ngày nghỉ"
                });
            }

            _context.RestaurantClosures.Remove(closure);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Xóa ngày nghỉ thành công",
                id = closure.Id,
                closureDate = closure.ClosureDate
            });
        }
    }

    public class CreateRestaurantClosureRequest
    {
        public DateOnly ClosureDate { get; set; }

        public string? Reason { get; set; }
    }
}
