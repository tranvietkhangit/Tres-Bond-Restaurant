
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

        public RestaurantClosuresController(
            RestaurantDbContext context)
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
                .Select(c => new
                {
                    c.Id,
                    c.ClosureDate,
                    c.Reason,
                    c.CreatedAt
                })
                .ToListAsync();

            return Ok(new
            {
                message = "Lấy danh sách ngày nghỉ thành công",
                data = closures
            });
        }

        // GET: api/RestaurantClosures/5
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetClosure(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID ngày nghỉ không hợp lệ"
                });
            }

            var closure = await _context.RestaurantClosures
                .AsNoTracking()
                .Where(c => c.Id == id)
                .Select(c => new
                {
                    c.Id,
                    c.ClosureDate,
                    c.Reason,
                    c.CreatedAt
                })
                .FirstOrDefaultAsync();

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
            var today = DateOnly.FromDateTime(DateTime.Now);

            if (request.ClosureDate < today)
            {
                return BadRequest(new
                {
                    message = "Không thể thiết lập ngày nghỉ trong quá khứ"
                });
            }
            var exists = await _context.RestaurantClosures
                .AnyAsync(c => c.ClosureDate == request.ClosureDate);

            if (exists)
            {
                return Conflict(new
                {
                    message = "Ngày này đã được thiết lập là ngày nghỉ",
                    date = request.ClosureDate.ToString("yyyy-MM-dd")
                });
            }
            var startOfDay = request.ClosureDate
                .ToDateTime(TimeOnly.MinValue);

            var endOfDay = startOfDay.AddDays(1);

            var activeReservations = await _context.Reservations
                .AsNoTracking()
                .Where(r =>
                    r.ReservationDateTime >= startOfDay &&
                    r.ReservationDateTime < endOfDay &&
                    (r.Status == "Pending" ||
                     r.Status == "Confirmed" ||
                     r.Status == "CheckedIn"))
                .Select(r => new
                {
                    r.Id,
                    r.Status,
                    r.GuestCount,
                    r.ReservationDateTime
                })
                .ToListAsync();

            if (activeReservations.Count > 0)
            {
                return Conflict(new
                {
                    message =
                        "Không thể thiết lập ngày nghỉ vì vẫn còn lượt đặt bàn cần xử lý",
                    date = request.ClosureDate.ToString("yyyy-MM-dd"),
                    reservationCount = activeReservations.Count,
                    reservations = activeReservations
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
                    data = new
                    {
                        closure.Id,
                        closure.ClosureDate,
                        closure.Reason,
                        closure.CreatedAt
                    }
                });
        }

        // DELETE: api/RestaurantClosures/5
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteClosure(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID ngày nghỉ không hợp lệ"
                });
            }

            var closure = await _context.RestaurantClosures
                .FirstOrDefaultAsync(c => c.Id == id);

            if (closure == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy ngày nghỉ"
                });
            }

            var deletedDate = closure.ClosureDate;

            _context.RestaurantClosures.Remove(closure);

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Xóa ngày nghỉ thành công",
                id,
                closureDate = deletedDate.ToString("yyyy-MM-dd")
            });
        }
    }

    public class CreateRestaurantClosureRequest
    {
        public DateOnly ClosureDate { get; set; }

        public string? Reason { get; set; }
    }
}
