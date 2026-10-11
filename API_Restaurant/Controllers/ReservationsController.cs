
using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ReservationsController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public ReservationsController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/Reservations/GetAllReservations
        [HttpGet("GetAllReservations")]
        public async Task<IActionResult> GetAllReservations()
        {
            var reservations = await _context.Reservations
                .AsNoTracking()
                .Include(r => r.RestaurantTable)
                .OrderByDescending(r => r.ReservationDateTime)
                .ToListAsync();

            return Ok(reservations);
        }

        // GET: api/Reservations/GetReservationById/1
        [HttpGet("GetReservationById/{id:int}")]
        public async Task<IActionResult> GetReservationById(int id)
        {
            var reservation = await _context.Reservations
                .AsNoTracking()
                .Include(r => r.RestaurantTable)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy thông tin đặt bàn"
                });
            }

            return Ok(reservation);
        }

        // POST: api/Reservations/AddReservation

        [HttpPost("AddReservation")]
        public async Task<IActionResult> AddReservation(
            Reservation reservation)
        {
            if (reservation.ReservationDateTime <= DateTime.Now)
            {
                return BadRequest(new
                {
                    message = "Thời gian đặt bàn phải ở trong tương lai"
                });
            }

            // Kiểm tra tài khoản khách hàng
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Id == reservation.UserId);

            if (user == null)
            {
                return BadRequest(new
                {
                    message = "Tài khoản khách hàng không tồn tại"
                });
            }

            RestaurantTable? table = null;

            // Chỉ truy vấn bàn theo ID, không nhận object bàn từ client
            if (reservation.RestaurantTableId.HasValue)
            {
                table = await _context.RestaurantTables
                    .FirstOrDefaultAsync(t =>
                        t.Id == reservation.RestaurantTableId.Value);

                if (table == null)
                {
                    return BadRequest(new
                    {
                        message = "Bàn được chọn không tồn tại"
                    });
                }

                if (table.Capacity < reservation.GuestCount)
                {
                    return BadRequest(new
                    {
                        message = "Sức chứa của bàn không đủ cho số lượng khách"
                    });
                }

                if (table.Status != "Available")
                {
                    return BadRequest(new
                    {
                        message = "Bàn hiện không khả dụng"
                    });
                }
            }

            // Không dùng navigation object do client gửi lên
            reservation.User = null;
            reservation.RestaurantTable = null;

            reservation.Status = "Pending";
            reservation.CreatedAt = DateTime.UtcNow;

            _context.Reservations.Add(reservation);
            await _context.SaveChangesAsync();

            // Truy vấn lại để trả về dữ liệu đã lưu chính xác
            var savedReservation = await _context.Reservations
                .AsNoTracking()
                .Include(r => r.User)
                .Include(r => r.RestaurantTable)
                .FirstAsync(r => r.Id == reservation.Id);

            return CreatedAtAction(
                nameof(GetReservationById),
                new { id = savedReservation.Id },
                savedReservation);
        }

    }
}
