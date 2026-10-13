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

        // Tổng sức chứa được tính từ bàn đang hoạt động.
        private async Task<int> GetTotalCapacityAsync()
        {
            return await _context.RestaurantTables
                .AsNoTracking()
                .Where(t => t.IsActive)
                .SumAsync(t => (int?)t.Capacity) ?? 0;
        }

        // GET: api/DinnerSlots
        [HttpGet]
        public async Task<IActionResult> GetDinnerSlots()
        {
            var totalCapacity = await GetTotalCapacityAsync();

            var slots = await _context.DinnerSlots
                .AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.StartTime)
                .Select(s => new
                {
                    s.Id,
                    s.Name,
                    s.StartTime,
                    s.EndTime
                })
                .ToListAsync();

            var result = slots.Select(s => new
            {
                s.Id,
                s.Name,
                s.StartTime,
                s.EndTime,
                Capacity = totalCapacity
            });

            return Ok(new
            {
                message = "Lấy danh sách khung giờ thành công",
                totalCapacity,
                data = result
            });
        }

        // GET: api/DinnerSlots/availability?date=2026-10-20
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

            var startOfDay = selectedDate.ToDateTime(TimeOnly.MinValue);
            var endOfDay = startOfDay.AddDays(1);
            var totalCapacity = await GetTotalCapacityAsync();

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
                var isPastSlot =
                    isToday && s.StartTime <= currentTime;

                var remainingCapacity = Math.Max(
                    0,
                    totalCapacity - s.ReservedGuests);

                return new
                {
                    s.Id,
                    s.Name,
                    s.StartTime,
                    s.EndTime,
                    Capacity = totalCapacity,
                    s.ReservedGuests,
                    RemainingCapacity = remainingCapacity,
                    IsPastSlot = isPastSlot,
                    IsAvailable =
                        !isPastSlot && remainingCapacity > 0
                };
            }).ToList();

            return Ok(new
            {
                date = selectedDate.ToString("yyyy-MM-dd"),
                isClosed = false,
                totalCapacity,
                message = "Kiểm tra sức chứa thành công",
                data = result
            });
        }
    }
}