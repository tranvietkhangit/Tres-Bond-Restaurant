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

        // GET: api/DinnerSlots/availability?date=2026-10-12
        [HttpGet("availability")]
        public async Task<IActionResult> GetAvailability(
            [FromQuery] DateOnly? date)
        {
            if (!date.HasValue)
            {
                return BadRequest(new
                {
                    message = "Vui lòng cung cấp ngày đặt bàn theo định dạng yyyy-MM-dd"
                });
            }

            var selectedDate = date.Value;
            var today = DateOnly.FromDateTime(DateTime.Now);

            if (selectedDate < today)
            {
                return BadRequest(new
                {
                    message = "Ngày đặt bàn không được ở trong quá khứ"
                });
            }

            var startDate = selectedDate.ToDateTime(TimeOnly.MinValue);
            var endDate = startDate.AddDays(1);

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
                            r.ReservationDateTime >= startDate &&
                            r.ReservationDateTime < endDate &&
                            (r.Status == "Pending" ||
                             r.Status == "Confirmed"))
                        .Sum(r => (int?)r.GuestCount) ?? 0
                })
                .ToListAsync();

            var now = DateTime.Now;
            var isToday = selectedDate == today;

            var result = slots.Select(s =>
            {
                var isPastSlot = isToday &&
                    s.EndTime <= now.TimeOfDay;

                var remainingCapacity = Math.Max(
                    0,
                    s.Capacity - s.ReservedGuests);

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
                    IsAvailable =
                        !isPastSlot &&
                        s.ReservedGuests < s.Capacity
                };
            });

            return Ok(new
            {
                date = selectedDate.ToString("yyyy-MM-dd"),
                message = "Kiểm tra sức chứa thành công",
                data = result
            });
        }
    }
}