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
                .Include(r => r.User)
                .Include(r => r.RestaurantTable)
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new
                {
                    r.Id,
                    r.UserId,
                    CustomerName = r.User != null ? r.User.FullName : null,
                    CustomerEmail = r.User != null ? r.User.Email : null,
                    r.ReservationDateTime,
                    r.GuestCount,
                    r.RestaurantTableId,
                    TableName = r.RestaurantTable != null
                        ? r.RestaurantTable.TableName
                        : null,
                    r.SpecialRequests,
                    r.Status,
                    r.CreatedAt
                })
                .ToListAsync();

            return Ok(reservations);
        }

        // GET: api/Reservations/GetReservationById/1
        [HttpGet("GetReservationById/{id}")]
        public async Task<IActionResult> GetReservationById(int id)
        {
            var reservation = await _context.Reservations
                .AsNoTracking()
                .Include(r => r.User)
                .Include(r => r.RestaurantTable)
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.UserId,
                    CustomerName = r.User != null
                        ? r.User.FullName
                        : null,
                    CustomerEmail = r.User != null
                        ? r.User.Email
                        : null,
                    r.ReservationDateTime,
                    r.GuestCount,
                    r.RestaurantTableId,
                    TableName = r.RestaurantTable != null
                        ? r.RestaurantTable.TableName
                        : null,
                    r.SpecialRequests,
                    r.Status,
                    r.CreatedAt
                })
                .FirstOrDefaultAsync();

            if (reservation == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy lượt đặt bàn"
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
        // POST: api/Reservations/CheckIn/1
        [HttpPost("CheckIn/{id}")]
        public async Task<IActionResult> CheckIn(int id)
        {
            var reservation = await _context.Reservations
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy lượt đặt bàn"
                });
            }

            if (reservation.Status != "Confirmed")
            {
                return BadRequest(new
                {
                    message = "Chỉ có thể check-in lượt đặt bàn đã được xác nhận"
                });
            }

            if (!reservation.RestaurantTableId.HasValue)
            {
                return BadRequest(new
                {
                    message = "Lượt đặt bàn chưa được gán bàn"
                });
            }

            var table = await _context.RestaurantTables
                .FirstOrDefaultAsync(t => t.Id == reservation.RestaurantTableId.Value);

            if (table == null)
            {
                return BadRequest(new
                {
                    message = "Không tìm thấy bàn của lượt đặt"
                });
            }

            var reservationHasActiveSession = await _context.DiningSessions
.AnyAsync(s => s.ReservationId == reservation.Id &&
                   s.Status == "Active");

            if (reservationHasActiveSession)
            {
                return BadRequest(new
                {
                    message = "Lượt đặt bàn này đã được check-in"
                });
            }

            var hasActiveSession = await _context.DiningSessions
                .AnyAsync(s => s.RestaurantTableId == table.Id &&
                               s.Status == "Active");

            if (hasActiveSession)
            {
                return BadRequest(new
                {
                    message = "Bàn này đang có phiên dùng bữa hoạt động"
                });
            }

            var session = new DiningSession
            {
                ReservationId = reservation.Id,
                RestaurantTableId = table.Id,
                UserId = reservation.UserId,
                StartedAt = DateTime.UtcNow,
                Status = "Active"
            };

            _context.DiningSessions.Add(session);

            table.Status = "Occupied";

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Check-in thành công",
                reservationId = reservation.Id,
                diningSessionId = session.Id,
                tableId = table.Id,
                tableName = table.TableName,
                sessionStatus = session.Status,
                tableStatus = table.Status
            });
        }
        [HttpPut("CancelReservation/{id}")]
        public async Task<IActionResult> CancelReservation(int id)
        {
            var reservation = await _context.Reservations
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy lượt đặt bàn"
                });
            }

            if (reservation.Status != "Pending" &&
                reservation.Status != "Confirmed")
            {
                return BadRequest(new
                {
                    message = "Chỉ được hủy lượt đặt bàn đang chờ xác nhận hoặc đã xác nhận"
                });
            }

            reservation.Status = "Cancelled";

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Hủy đặt bàn thành công",
                reservationId = reservation.Id,
                status = reservation.Status
            });
        }
        // PUT: api/Reservations/ConfirmReservation/1
        [HttpPut("ConfirmReservation/{id}")]
        public async Task<IActionResult> ConfirmReservation(int id)
        {
            var reservation = await _context.Reservations
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy lượt đặt bàn"
                });
            }

            if (reservation.Status != "Pending")
            {
                return BadRequest(new
                {
                    message = "Chỉ có thể xác nhận lượt đặt bàn đang chờ xác nhận"
                });
            }

            reservation.Status = "Confirmed";

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Xác nhận đặt bàn thành công",
                reservationId = reservation.Id,
                status = reservation.Status
            });
        }
        // PUT: api/Reservations/EndDiningSession/1
        [HttpPut("EndDiningSession/{id}")]
        public async Task<IActionResult> EndDiningSession(int id)
        {
            var session = await _context.DiningSessions
                .FirstOrDefaultAsync(s => s.Id == id);

            if (session == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            if (session.Status != "Active")
            {
                return BadRequest(new
                {
                    message = "Chỉ có thể kết thúc phiên dùng bữa đang hoạt động"
                });
            }

            var table = await _context.RestaurantTables
                .FirstOrDefaultAsync(t => t.Id == session.RestaurantTableId);

            if (table == null)
            {
                return BadRequest(new
                {
                    message = "Không tìm thấy bàn của phiên dùng bữa"
                });
            }

            session.Status = "Completed";
            session.EndedAt = DateTime.UtcNow;

            // Chỉ giải phóng bàn nếu không còn phiên nào khác đang hoạt động
            var hasOtherActiveSession = await _context.DiningSessions
                .AnyAsync(s => s.RestaurantTableId == table.Id
                            && s.Id != session.Id
                            && s.Status == "Active");

            if (!hasOtherActiveSession)
            {
                table.Status = "Available";
            }

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Kết thúc phiên dùng bữa thành công",
                diningSessionId = session.Id,
                sessionStatus = session.Status,
                startedAt = session.StartedAt,
                endedAt = session.EndedAt,
                tableId = table.Id,
                tableName = table.TableName,
                tableStatus = table.Status
            });
        }
    }
}
