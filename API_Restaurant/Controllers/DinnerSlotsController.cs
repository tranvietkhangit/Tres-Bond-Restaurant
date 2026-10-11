
using API_Restaurant.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [AllowAnonymous]
    public class DinnerSlotsController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public DinnerSlotsController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/DinnerSlots
        [HttpGet]
        public async Task<IActionResult> GetDinnerSlots()
        {
            var slots = await _context.DinnerSlots
                .AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.StartTime)
                .Select(s => new
                {
                    s.Id,
                    s.Name,
                    s.StartTime,
                    s.EndTime,
                    s.Capacity
                })
                .ToListAsync();

            return Ok(new
            {
                message = "Lấy danh sách khung giờ thành công",
                data = slots
            });
        }
        [HttpGet("availability")]
        public async Task<IActionResult> GetAvailability(
            [FromQuery] DateOnly? date)
        {
            if (!date.HasValue)
            {
                return BadRequest(new
                {
                    message =
                        "Vui lòng cung cấp ngày đặt bàn theo định dạng yyyy-MM-dd"
                });
            }

            var selectedDate = date.Value;
            var now = DateTime.Now;
            var today = DateOnly.FromDateTime(now);
            if (selectedDate < today)
            {
                return BadRequest(new
                {
                    message = "Ngày đặt bàn không được ở trong quá khứ"
                });
            }
            var closure = await _context.RestaurantClosures
                .AsNoTracking()
                .Where(c => c.ClosureDate == selectedDate)
                .Select(c => new
                {
                    c.ClosureDate,
                    c.Reason
                })
                .FirstOrDefaultAsync();

            if (closure != null)
            {
                return Ok(new
                {
                    date = selectedDate.ToString("yyyy-MM-dd"),
                    isClosed = true,
                    message =
                        "Nhà hàng nghỉ vào ngày này, không nhận đặt bàn",
                    reason = closure.Reason,
                    data = Array.Empty<object>()
                });
            }
            var startOfDay = selectedDate
                .ToDateTime(TimeOnly.MinValue);

            var endOfDay = startOfDay.AddDays(1);
            var slots = await _context.DinnerSlots
                .AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.StartTime)
                .Select(s => new
                {
                    s.Id,
                    s.Name,
                    s.StartTime,
                    s.EndTime,
                    s.Capacity,

                    ReservedGuests = _context.Reservations
                        .Where(r =>
                            r.DinnerSlotId == s.Id &&
                            r.ReservationDateTime >= startOfDay &&
                            r.ReservationDateTime < endOfDay &&
                            (r.Status == "Pending" ||
                             r.Status == "Confirmed" ||
                             r.Status == "CheckedIn"))
                        .Sum(r => (int?)r.GuestCount) ?? 0
                })
                .ToListAsync();
            var isToday = selectedDate == today;
            var currentTime = now.TimeOfDay;

            var result = slots.Select(s =>
            {
                var isPastSlot = isToday &&
                    s.StartTime <= currentTime;

                var remainingCapacity = Math.Max(
                    0,
                    s.Capacity - s.ReservedGuests);

                var isAvailable =
                    !isPastSlot &&
                    remainingCapacity > 0;

                return new
                {
                    s.Id,
                    s.Name,
                    s.StartTime,
                    s.EndTime,
                    s.Capacity,
                    s.ReservedGuests,
                    RemainingCapacity = remainingCapacity,
                    IsPastSlot = isPastSlot,
                    IsAvailable = isAvailable
                };
            }).ToList();
            return Ok(new
            {
                date = selectedDate.ToString("yyyy-MM-dd"),
                isClosed = false,
                message = "Kiểm tra sức chứa thành công",
                data = result
            });
        }
    }
}
