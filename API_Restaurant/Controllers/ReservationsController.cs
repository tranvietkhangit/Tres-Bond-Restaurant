
using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Claims;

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
        [Authorize(Roles = "Admin,Receptionist")]
        [HttpGet("GetAllReservations")]
        public async Task<IActionResult> GetAllReservations()
        {
            var reservations = await _context.Reservations
                .AsNoTracking()
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new
                {
                    r.Id,
                    r.UserId,
                    CustomerName = r.User != null ? r.User.FullName : null,
                    CustomerEmail = r.User != null ? r.User.Email : null,
                    r.ReservationDateTime,
                    r.GuestCount,
                    r.DinnerSlotId,
                    DinnerSlotName = r.DinnerSlot != null
                        ? r.DinnerSlot.Name : null,
                    r.RestaurantTableId,
                    TableName = r.RestaurantTable != null
                        ? r.RestaurantTable.TableName : null,
                    r.SpecialRequests,
                    r.Status,
                    r.CreatedAt
                })
                .ToListAsync();

            return Ok(reservations);
        }

        // GET: api/Reservations/GetReservationById/1
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        [HttpGet("GetReservationById/{id:int}")]
        public async Task<IActionResult> GetReservationById(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "ID lượt đặt bàn không hợp lệ" });

            var reservation = await _context.Reservations
                .AsNoTracking()
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.UserId,
                    CustomerName = r.User != null ? r.User.FullName : null,
                    CustomerEmail = r.User != null ? r.User.Email : null,
                    r.ReservationDateTime,
                    r.GuestCount,
                    r.DinnerSlotId,
                    DinnerSlotName = r.DinnerSlot != null
                        ? r.DinnerSlot.Name : null,
                    r.RestaurantTableId,
                    TableName = r.RestaurantTable != null
                        ? r.RestaurantTable.TableName : null,
                    r.SpecialRequests,
                    r.Status,
                    r.CreatedAt
                })
                .FirstOrDefaultAsync();

            if (reservation == null)
                return NotFound(new { message = "Không tìm thấy lượt đặt bàn" });

            if (User.IsInRole("Customer"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

                if (string.IsNullOrWhiteSpace(userId) ||
                    reservation.UserId != userId)
                {
                    return Forbid();
                }
            }

            return Ok(reservation);
        }

        // GET: api/Reservations/MyReservations
        [Authorize(Roles = "Customer")]
        [HttpGet("MyReservations")]
        public async Task<IActionResult> GetMyReservations()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized(new
                {
                    message = "Không xác định được tài khoản đăng nhập"
                });
            }

            var reservations = await _context.Reservations
                .AsNoTracking()
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new
                {
                    r.Id,
                    r.ReservationDateTime,
                    r.GuestCount,
                    r.DinnerSlotId,
                    DinnerSlotName = r.DinnerSlot != null
                        ? r.DinnerSlot.Name : null,
                    r.RestaurantTableId,
                    TableName = r.RestaurantTable != null
                        ? r.RestaurantTable.TableName : null,
                    r.SpecialRequests,
                    r.Status,
                    r.CreatedAt
                })
                .ToListAsync();

            return Ok(new
            {
                message = "Lấy lịch sử đặt bàn thành công",
                data = reservations
            });
        }

        // POST: api/Reservations/AddReservation
        [Authorize(Roles = "Customer")]
        [HttpPost("AddReservation")]
        public async Task<IActionResult> AddReservation(
            [FromBody] CreateReservationRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized(new
                {
                    message = "Không xác định được tài khoản đăng nhập"
                });
            }

            var today = DateOnly.FromDateTime(DateTime.Now);

            if (request.ReservationDate < today)
            {
                return BadRequest(new
                {
                    message = "Ngày đặt bàn không được ở trong quá khứ"
                });
            }

            var userExists = await _context.Users
                .AnyAsync(u => u.Id == userId);

            if (!userExists)
            {
                return Unauthorized(new
                {
                    message = "Tài khoản không tồn tại"
                });
            }

            if (request.GuestCount < 1 || request.GuestCount > 12)
            {
                return BadRequest(new
                {
                    message = "Số lượng khách phải từ 1 đến 12 người"
                });
            }

            var slot = await _context.DinnerSlots
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.Id == request.DinnerSlotId && s.IsActive);

            if (slot == null)
            {
                return BadRequest(new
                {
                    message = "Khung giờ không tồn tại hoặc đã ngừng hoạt động"
                });
            }

            var reservationDateTime = request.ReservationDate
                .ToDateTime(TimeOnly.FromTimeSpan(slot.StartTime));

            if (reservationDateTime <= DateTime.Now)
            {
                return BadRequest(new
                {
                    message = "Khung giờ đã qua, vui lòng chọn thời gian khác"
                });
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var closure = await _context.RestaurantClosures
    .AsNoTracking()
    .FirstOrDefaultAsync(c =>
        c.ClosureDate == request.ReservationDate);

                if (closure != null)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Nhà hàng nghỉ vào ngày đã chọn, không thể đặt bàn",
                        date = request.ReservationDate.ToString("yyyy-MM-dd"),
                        reason = closure.Reason
                    });
                }
                var startOfDay = request.ReservationDate
                    .ToDateTime(TimeOnly.MinValue);

                var endOfDay = startOfDay.AddDays(1);

                var reservedGuests = await _context.Reservations
                    .Where(r =>
                        r.DinnerSlotId == slot.Id &&
                        r.ReservationDateTime >= startOfDay &&
                        r.ReservationDateTime < endOfDay &&
                        (r.Status == "Pending" ||
                         r.Status == "Confirmed"))
                    .SumAsync(r => (int?)r.GuestCount) ?? 0;

                if (reservedGuests + request.GuestCount > slot.Capacity)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Khung giờ không đủ sức chứa",
                        slotId = slot.Id,
                        slotName = slot.Name,
                        capacity = slot.Capacity,
                        reservedGuests,
                        remainingCapacity = Math.Max(
                            0, slot.Capacity - reservedGuests)
                    });
                }

                var reservation = new Reservation
                {
                    UserId = userId,
                    ReservationDateTime = reservationDateTime,
                    GuestCount = request.GuestCount,
                    DinnerSlotId = slot.Id,
                    RestaurantTableId = null,
                    SpecialRequests = string.IsNullOrWhiteSpace(
                        request.SpecialRequests)
                            ? null
                            : request.SpecialRequests.Trim(),
                    Status = "Pending",
                    CreatedAt = DateTime.UtcNow
                };

                _context.Reservations.Add(reservation);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return CreatedAtAction(
                    nameof(GetReservationById),
                    new { id = reservation.Id },
                    new
                    {
                        message = "Đặt bàn thành công, đang chờ xác nhận",
                        data = new
                        {
                            reservation.Id,
                            reservation.UserId,
                            reservation.ReservationDateTime,
                            reservation.GuestCount,
                            reservation.DinnerSlotId,
                            dinnerSlotName = slot.Name,
                            slotStartTime = slot.StartTime,
                            slotEndTime = slot.EndTime,
                            reservation.RestaurantTableId,
                            reservation.SpecialRequests,
                            reservation.Status,
                            reservation.CreatedAt
                        }
                    });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        // POST: api/Reservations/CheckIn/1
        [Authorize(Roles = "Admin,Receptionist")]
        [HttpPost("CheckIn/{id:int}")]
        public async Task<IActionResult> CheckIn(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "ID lượt đặt bàn không hợp lệ" });

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var reservation = await _context.Reservations
                    .FirstOrDefaultAsync(r => r.Id == id);

                if (reservation == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new
                    {
                        message = "Không tìm thấy lượt đặt bàn"
                    });
                }
                var reservationDate = DateOnly.FromDateTime(
    reservation.ReservationDateTime);

                var closure = await _context.RestaurantClosures
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c =>
                        c.ClosureDate == reservationDate);

                if (closure != null)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Nhà hàng nghỉ vào ngày của lượt đặt này, không thể check-in",
                        reservationId = reservation.Id,
                        date = reservationDate.ToString("yyyy-MM-dd"),
                        reason = closure.Reason
                    });
                }
                if (reservation.Status != "Confirmed")
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Chỉ có thể check-in lượt đặt bàn đã được xác nhận"
                    });
                }

                if (!reservation.RestaurantTableId.HasValue)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Lượt đặt bàn chưa được gán bàn"
                    });
                }

                var table = await _context.RestaurantTables
                    .FirstOrDefaultAsync(t =>
                        t.Id == reservation.RestaurantTableId.Value);

                if (table == null)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Không tìm thấy bàn của lượt đặt"
                    });
                }

                if (table.Capacity < reservation.GuestCount)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Sức chứa bàn không đủ cho số lượng khách"
                    });
                }

                if (table.Status != "Available" &&
                    table.Status != "Reserved")
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Bàn hiện không thể sử dụng"
                    });
                }

                var reservationHasActiveSession =
                    await _context.DiningSessions.AnyAsync(s =>
                        s.ReservationId == reservation.Id &&
                        s.Status == "Active");

                if (reservationHasActiveSession)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Lượt đặt bàn này đã được check-in"
                    });
                }

                var tableHasActiveSession =
                    await _context.DiningSessions.AnyAsync(s =>
                        s.RestaurantTableId == table.Id &&
                        s.Status == "Active");

                if (tableHasActiveSession)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Bàn này đang có phiên dùng bữa hoạt động"
                    });
                }

                // Không cho hai lượt đặt cùng khung giờ dùng chung một bàn.
                var tableHasConflictingReservation =
                    await _context.Reservations.AnyAsync(r =>
                        r.Id != reservation.Id &&
                        r.RestaurantTableId == table.Id &&
                        r.DinnerSlotId == reservation.DinnerSlotId &&
                        r.ReservationDateTime.Date ==
                            reservation.ReservationDateTime.Date &&
                        (r.Status == "Pending" ||
                         r.Status == "Confirmed" ||
                         r.Status == "CheckedIn"));

                if (tableHasConflictingReservation)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Bàn này đã được phân cho lượt đặt khác trong cùng khung giờ"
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
                reservation.Status = "CheckedIn";

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Check-in thành công",
                    reservationId = reservation.Id,
                    reservationStatus = reservation.Status,
                    diningSessionId = session.Id,
                    tableId = table.Id,
                    tableName = table.TableName,
                    sessionStatus = session.Status,
                    tableStatus = table.Status
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // PUT: api/Reservations/ConfirmReservation/1
        [Authorize(Roles = "Admin,Receptionist")]
        [HttpPut("ConfirmReservation/{id:int}")]
        public async Task<IActionResult> ConfirmReservation(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "ID lượt đặt bàn không hợp lệ" });

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var reservation = await _context.Reservations
                    .FirstOrDefaultAsync(r => r.Id == id);

                if (reservation == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new
                    {
                        message = "Không tìm thấy lượt đặt bàn"
                    });
                }

                if (reservation.Status != "Pending")
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Chỉ có thể xác nhận lượt đặt bàn đang chờ xử lý"
                    });
                }
                var reservationDate = DateOnly.FromDateTime(
    reservation.ReservationDateTime);

                var closure = await _context.RestaurantClosures
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c =>
                        c.ClosureDate == reservationDate);

                if (closure != null)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Nhà hàng nghỉ vào ngày của lượt đặt này, không thể xác nhận",
                        reservationId = reservation.Id,
                        date = reservationDate.ToString("yyyy-MM-dd"),
                        reason = closure.Reason
                    });
                }
                var slot = await _context.DinnerSlots
                    .FirstOrDefaultAsync(s =>
                        s.Id == reservation.DinnerSlotId && s.IsActive);

                if (slot == null)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Khung giờ không tồn tại hoặc đã ngừng hoạt động"
                    });
                }

                var startOfDay = reservation.ReservationDateTime.Date;
                var endOfDay = startOfDay.AddDays(1);

                var reservedGuests = await _context.Reservations
                    .Where(r =>
                        r.Id != reservation.Id &&
                        r.DinnerSlotId == reservation.DinnerSlotId &&
                        r.ReservationDateTime >= startOfDay &&
                        r.ReservationDateTime < endOfDay &&
                        (r.Status == "Pending" ||
                         r.Status == "Confirmed"))
                    .SumAsync(r => (int?)r.GuestCount) ?? 0;

                if (reservedGuests + reservation.GuestCount > slot.Capacity)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Không đủ sức chứa để xác nhận lượt đặt bàn",
                        capacity = slot.Capacity,
                        reservedGuests,
                        requestedGuests = reservation.GuestCount
                    });
                }

                reservation.Status = "Confirmed";

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Xác nhận đặt bàn thành công",
                    reservationId = reservation.Id,
                    status = reservation.Status
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // PUT: api/Reservations/CancelReservation/1
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        [HttpPut("CancelReservation/{id:int}")]
        public async Task<IActionResult> CancelReservation(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "ID lượt đặt bàn không hợp lệ" });

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var reservation = await _context.Reservations
                    .FirstOrDefaultAsync(r => r.Id == id);

                if (reservation == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new
                    {
                        message = "Không tìm thấy lượt đặt bàn"
                    });
                }

                if (User.IsInRole("Customer"))
                {
                    var userId = User.FindFirstValue(
                        ClaimTypes.NameIdentifier);

                    if (string.IsNullOrWhiteSpace(userId) ||
                        reservation.UserId != userId)
                    {
                        await transaction.RollbackAsync();
                        return Forbid();
                    }
                }

                if (reservation.Status != "Pending" &&
                    reservation.Status != "Confirmed")
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Chỉ được hủy lượt đặt bàn đang chờ xác nhận hoặc đã xác nhận"
                    });
                }

                reservation.Status = "Cancelled";

                if (reservation.RestaurantTableId.HasValue)
                {
                    var table = await _context.RestaurantTables
                        .FirstOrDefaultAsync(t =>
                            t.Id == reservation.RestaurantTableId.Value);

                    if (table != null && table.Status == "Reserved")
                    {
                        var hasActiveSession = await _context.DiningSessions
                            .AnyAsync(s =>
                                s.RestaurantTableId == table.Id &&
                                s.Status == "Active");

                        var hasOtherReservation = await _context.Reservations
                            .AnyAsync(r =>
                                r.Id != reservation.Id &&
                                r.RestaurantTableId == table.Id &&
                                (r.Status == "Pending" ||
                                 r.Status == "Confirmed" ||
                                 r.Status == "CheckedIn"));

                        if (!hasActiveSession && !hasOtherReservation)
                        {
                            table.Status = "Available";
                        }
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Hủy đặt bàn thành công",
                    reservationId = reservation.Id,
                    status = reservation.Status
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        // PUT: api/Reservations/EndDiningSession/1
        [Authorize(Roles = "Admin,Receptionist")]
        [HttpPut("EndDiningSession/{id:int}")]
        public async Task<IActionResult> EndDiningSession(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "ID phiên dùng bữa không hợp lệ" });

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var session = await _context.DiningSessions
                    .FirstOrDefaultAsync(s => s.Id == id);

                if (session == null)
                {
                    await transaction.RollbackAsync();
                    return NotFound(new
                    {
                        message = "Không tìm thấy phiên dùng bữa"
                    });
                }

                if (session.Status != "Active")
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Chỉ có thể kết thúc phiên dùng bữa đang hoạt động"
                    });
                }

                var table = await _context.RestaurantTables
                    .FirstOrDefaultAsync(t =>
                        t.Id == session.RestaurantTableId);

                if (table == null)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Không tìm thấy bàn của phiên dùng bữa"
                    });
                }

                session.Status = "Completed";
                session.EndedAt = DateTime.UtcNow;

                var hasOtherActiveSession = await _context.DiningSessions
                    .AnyAsync(s =>
                        s.RestaurantTableId == table.Id &&
                        s.Id != session.Id &&
                        s.Status == "Active");

                if (!hasOtherActiveSession)
                {
                    var hasUpcomingReservation =
                        await _context.Reservations.AnyAsync(r =>
                            r.RestaurantTableId == table.Id &&
                            r.ReservationDateTime > DateTime.Now &&
                            (r.Status == "Pending" ||
                             r.Status == "Confirmed"));

                    table.Status = hasUpcomingReservation
                        ? "Reserved"
                        : "Available";
                }
                else
                {
                    table.Status = "Occupied";
                }

                if (session.ReservationId.HasValue)
                {
                    var reservation = await _context.Reservations
                        .FirstOrDefaultAsync(r =>
                            r.Id == session.ReservationId.Value);

                    if (reservation != null &&
                        reservation.Status == "CheckedIn")
                    {
                        reservation.Status = "Completed";
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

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
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
    }
}
