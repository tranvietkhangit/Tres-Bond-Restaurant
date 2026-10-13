using API_Restaurant.Services;
using Microsoft.Extensions.Configuration;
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
        private readonly BookingPaymentService _bookingPaymentService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ReservationsController> _logger;
        public ReservationsController(
    RestaurantDbContext context,
    BookingPaymentService bookingPaymentService,
    IConfiguration configuration,
    ILogger<ReservationsController> logger)
        {
            _context = context;
            _bookingPaymentService = bookingPaymentService;
            _configuration = configuration;
            _logger = logger;
        }

        // Các trạng thái đang chiếm sức chứa của khung giờ.
        private static readonly string[] ActiveReservationStatuses =
        {
            "Pending", "Confirmed", "CheckedIn"
        };

        private async Task<int> GetTotalCapacityAsync()
        {
            return await _context.RestaurantTables
                .Where(t => t.IsActive)
                .SumAsync(t => (int?)t.Capacity) ?? 0;
        }

        private async Task<int> GetReservedGuestsAsync(
            int slotId,
            DateTime startOfDay,
            DateTime endOfDay,
            int? excludeReservationId = null)
        {
            return await _context.Reservations
                .Where(r =>
                    r.DinnerSlotId == slotId &&
                    r.ReservationDateTime >= startOfDay &&
                    r.ReservationDateTime < endOfDay &&
                    (!excludeReservationId.HasValue ||
                     r.Id != excludeReservationId.Value) &&
                    ActiveReservationStatuses.Contains(r.Status))
                .SumAsync(r => (int?)r.GuestCount) ?? 0;
        }

        private async Task<bool> IsRestaurantClosedAsync(
            DateOnly date)
        {
            return await _context.RestaurantClosures
                .AnyAsync(c => c.ClosureDate == date);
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
                    CustomerName = r.User != null
                        ? r.User.FullName : null,
                    CustomerEmail = r.User != null
                        ? r.User.Email : null,
                    r.ReservationDateTime,
                    r.GuestCount,
                    r.DinnerSlotId,
                    DinnerSlotName = r.DinnerSlot != null
                        ? r.DinnerSlot.Name : null,
                    r.RestaurantTableId,
                    TableName = r.RestaurantTable != null
                        ? r.RestaurantTable.TableName : null,
                    r.SpecialRequests,
                    r.ContactName,
                    r.ContactPhone,
                    r.ContactEmail,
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
                return BadRequest(new
                {
                    message = "ID lượt đặt bàn không hợp lệ"
                });

            var reservation = await _context.Reservations
                .AsNoTracking()
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.UserId,
                    CustomerName = r.User != null
                        ? r.User.FullName : null,
                    CustomerEmail = r.User != null
                        ? r.User.Email : null,
                    r.ReservationDateTime,
                    r.GuestCount,
                    r.DinnerSlotId,
                    DinnerSlotName = r.DinnerSlot != null
                        ? r.DinnerSlot.Name : null,
                    r.RestaurantTableId,
                    TableName = r.RestaurantTable != null
                        ? r.RestaurantTable.TableName : null,
                    r.SpecialRequests,
                    r.ContactName,
                    r.ContactPhone,
                    r.ContactEmail,
                    r.Status,
                    r.CreatedAt
                })
                .FirstOrDefaultAsync();

            if (reservation == null)
                return NotFound(new
                {
                    message = "Không tìm thấy lượt đặt bàn"
                });

            if (User.IsInRole("Customer"))
            {
                var userId = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (string.IsNullOrWhiteSpace(userId) ||
                    reservation.UserId != userId)
                    return Forbid();
            }

            return Ok(reservation);
        }

        // GET: api/Reservations/MyReservations
        [Authorize(Roles = "Customer")]
        [HttpGet("MyReservations")]
        public async Task<IActionResult> GetMyReservations()
        {
            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new
                {
                    message = "Không xác định được tài khoản đăng nhập"
                });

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
                    r.ContactName,
                    r.ContactPhone,
                    r.ContactEmail,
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

        // GET: api/Reservations/TableAvailability?date=2026-10-20&dinnerSlotId=1
        // Công khai, chỉ trả ID bàn; không lộ thông tin khách.
        // Quy tắc khớp với AddReservation (bàn ngừng hoạt động, bàn không
        // ở trạng thái Available, bàn đã có lượt đặt cùng khung giờ).
        // AddReservation vẫn kiểm tra lại độc lập khi ghi nhận.
        [AllowAnonymous]
        [HttpGet("TableAvailability")]
        public async Task<IActionResult> GetTableAvailability(
            [FromQuery] DateOnly? date,
            [FromQuery] int dinnerSlotId)
        {
            if (!date.HasValue || dinnerSlotId <= 0)
            {
                return BadRequest(new
                {
                    message =
                        "Vui lòng cung cấp date (yyyy-MM-dd) và dinnerSlotId"
                });
            }

            var selectedDate = date.Value;

            if (selectedDate < DateOnly.FromDateTime(DateTime.Now))
            {
                return BadRequest(new
                {
                    message = "Ngày đặt bàn không được ở trong quá khứ"
                });
            }

            var slot = await _context.DinnerSlots
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.Id == dinnerSlotId && s.IsActive);

            if (slot == null)
            {
                return BadRequest(new
                {
                    message = "Khung giờ không tồn tại hoặc đã ngừng hoạt động"
                });
            }

            var closure = await _context.RestaurantClosures
                .AsNoTracking()
                .Where(c => c.ClosureDate == selectedDate)
                .Select(c => c.Reason)
                .FirstOrDefaultAsync();

            var isClosed = await IsRestaurantClosedAsync(selectedDate);

            if (isClosed)
            {
                return Ok(new
                {
                    date = selectedDate.ToString("yyyy-MM-dd"),
                    dinnerSlotId,
                    isClosed = true,
                    isPastSlot = false,
                    reason = closure,
                    unavailableTableIds = Array.Empty<int>()
                });
            }

            var startOfDay = selectedDate.ToDateTime(TimeOnly.MinValue);
            var endOfDay = startOfDay.AddDays(1);

            var reservedTableIds = await _context.Reservations
                .AsNoTracking()
                .Where(r =>
                    r.DinnerSlotId == dinnerSlotId &&
                    r.RestaurantTableId != null &&
                    r.ReservationDateTime >= startOfDay &&
                    r.ReservationDateTime < endOfDay &&
                    ActiveReservationStatuses.Contains(r.Status))
                .Select(r => r.RestaurantTableId!.Value)
                .ToListAsync();

            var blockedTableIds = await _context.RestaurantTables
                .AsNoTracking()
                .Where(t => !t.IsActive || t.Status == "Occupied")
                .Select(t => t.Id)
                .ToListAsync();

            var slotStart = selectedDate
                .ToDateTime(TimeOnly.FromTimeSpan(slot.StartTime));

            return Ok(new
            {
                date = selectedDate.ToString("yyyy-MM-dd"),
                dinnerSlotId,
                isClosed = false,
                isPastSlot = slotStart <= DateTime.Now,
                reason = (string?)null,
                unavailableTableIds = reservedTableIds
                    .Union(blockedTableIds)
                    .Distinct()
                    .ToList()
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

            if (request.GuestCount < 1 || request.GuestCount > 12)
            {
                return BadRequest(new
                {
                    message = "Số lượng khách phải từ 1 đến 12 người"
                });
            }

            if (request.DinnerSlotId <= 0)
            {
                return BadRequest(new
                {
                    message = "Vui lòng chọn khung giờ hợp lệ"
                });
            }

            if (request.RestaurantTableId <= 0)
            {
                return BadRequest(new
                {
                    message = "Vui lòng chọn bàn hợp lệ"
                });
            }

            if (!string.IsNullOrWhiteSpace(request.SpecialRequests) &&
                request.SpecialRequests.Length > 500)
            {
                return BadRequest(new
                {
                    message = "Yêu cầu đặc biệt không được vượt quá 500 ký tự"
                });
            }

            // Thông tin liên hệ bắt buộc ở bước "Thông tin cá nhân".
            var contactName = request.ContactName?.Trim();
            var contactEmail = request.ContactEmail?.Trim();
            var contactPhone = new string(
                (request.ContactPhone ?? string.Empty)
                    .Where(c => !char.IsWhiteSpace(c) &&
                                c != '.' && c != '-')
                    .ToArray());

            if (string.IsNullOrWhiteSpace(contactName) ||
                contactName.Length > 100)
            {
                return BadRequest(new
                {
                    message = "Vui lòng nhập họ tên (tối đa 100 ký tự)"
                });
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(
                    contactPhone, @"^(0|\+84)\d{9}$"))
            {
                return BadRequest(new
                {
                    message = "Số điện thoại không hợp lệ"
                });
            }

            if (string.IsNullOrWhiteSpace(contactEmail) ||
                contactEmail.Length > 256 ||
                !new System.ComponentModel.DataAnnotations
                    .EmailAddressAttribute().IsValid(contactEmail))
            {
                return BadRequest(new
                {
                    message = "Email không hợp lệ"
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

            var depositAmount = _configuration.GetValue<int>(
                "BookingPayment:DepositAmount");

            // Mức cọc tùy chỉnh của bàn được áp dụng cho lượt đặt mới.
            // Null: dùng mức cọc mặc định trong appsettings.
            var tableDeposit = await _context.RestaurantTables
                .AsNoTracking()
                .Where(t => t.Id == request.RestaurantTableId)
                .Select(t => t.DepositAmount)
                .FirstOrDefaultAsync();
            if (tableDeposit.HasValue)
                depositAmount = decimal.ToInt32(tableDeposit.Value);

            var expirationMinutes = _configuration.GetValue<int>(
                "BookingPayment:ExpirationMinutes");

            if (depositAmount <= 0 || expirationMinutes <= 0)
            {
                return StatusCode(500, new
                {
                    message = "Cấu hình thanh toán cọc không hợp lệ"
                });
            }

            var returnUrl = _configuration["PayOS:ReturnUrl"];
            var cancelUrl = _configuration["PayOS:CancelUrl"];

            if (string.IsNullOrWhiteSpace(returnUrl) ||
                string.IsNullOrWhiteSpace(cancelUrl))
            {
                return StatusCode(500, new
                {
                    message = "Thiếu cấu hình URL trả về PayOS"
                });
            }

            Reservation reservation;
            PaymentTransaction paymentTransaction;

            // Bước 1: Kiểm tra điều kiện và tạo đặt bàn cùng giao dịch cọc.
            await using (var dbTransaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable))
            {
                try
                {
                    if (await IsRestaurantClosedAsync(request.ReservationDate))
                    {
                        await dbTransaction.RollbackAsync();

                        var reason = await _context.RestaurantClosures
                            .AsNoTracking()
                            .Where(c => c.ClosureDate == request.ReservationDate)
                            .Select(c => c.Reason)
                            .FirstOrDefaultAsync();

                        return Conflict(new
                        {
                            message = "Nhà hàng nghỉ vào ngày đã chọn",
                            reason
                        });
                    }

                    var table = await _context.RestaurantTables
                        .FirstOrDefaultAsync(t =>
                            t.Id == request.RestaurantTableId);

                    if (table == null || !table.IsActive)
                    {
                        await dbTransaction.RollbackAsync();

                        return BadRequest(new
                        {
                            message = "Bàn không tồn tại hoặc đã ngừng hoạt động"
                        });
                    }

                    if (table.Capacity < request.GuestCount)
                    {
                        await dbTransaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Sức chứa bàn không đủ cho số lượng khách"
                        });
                    }

                    if (table.Status == "Occupied")
                    {
                        await dbTransaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Bàn hiện không khả dụng"
                        });
                    }

                    var startOfDay = request.ReservationDate
                        .ToDateTime(TimeOnly.MinValue);

                    var endOfDay = startOfDay.AddDays(1);

                    var totalCapacity = await GetTotalCapacityAsync();

                    if (totalCapacity == 0)
                    {
                        await dbTransaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Nhà hàng hiện chưa có bàn hoạt động"
                        });
                    }

                    var reservedGuests = await GetReservedGuestsAsync(
                        slot.Id,
                        startOfDay,
                        endOfDay);

                    if (reservedGuests + request.GuestCount > totalCapacity)
                    {
                        await dbTransaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Khung giờ không đủ sức chứa",
                            capacity = totalCapacity,
                            reservedGuests
                        });
                    }

                    var tableAlreadyReserved = await _context.Reservations
                        .AnyAsync(r =>
                            r.RestaurantTableId == table.Id &&
                            r.DinnerSlotId == slot.Id &&
                            r.ReservationDateTime >= startOfDay &&
                            r.ReservationDateTime < endOfDay &&
                            ActiveReservationStatuses.Contains(r.Status));

                    if (tableAlreadyReserved)
                    {
                        await dbTransaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Bàn đã có lượt đặt trong khung giờ này"
                        });
                    }

                    reservation = new Reservation
                    {
                        UserId = userId,
                        ReservationDateTime = reservationDateTime,
                        GuestCount = request.GuestCount,
                        DinnerSlotId = slot.Id,
                        RestaurantTableId = table.Id,
                        SpecialRequests = string.IsNullOrWhiteSpace(
                            request.SpecialRequests)
                            ? null
                            : request.SpecialRequests.Trim(),
                        ContactName = contactName,
                        ContactPhone = contactPhone,
                        ContactEmail = contactEmail,
                        Status = "Pending",
                        CreatedAt = DateTime.UtcNow
                    };

                    _context.Reservations.Add(reservation);
                    await _context.SaveChangesAsync();

                    // Tạo mã đơn hàng PayOS và kiểm tra trùng mã.
                    long orderCode;

                    do
                    {
                        orderCode =
                            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000
                            + Random.Shared.Next(100, 999);
                    }
                    while (await _context.PaymentTransactions
                        .AnyAsync(t => t.PayOSOrderCode == orderCode));

                    paymentTransaction = new PaymentTransaction
                    {
                        ReservationId = reservation.Id,
                        TransactionType = "Payment",
                        PaymentMethod = "BankTransfer",
                        Amount = depositAmount,
                        Status = "Pending",
                        PayOSOrderCode = orderCode,
                        ExpiresAt = DateTime.UtcNow.AddMinutes(expirationMinutes),
                        Notes = "Tiền cọc đặt bàn",
                        CreatedAt = DateTime.UtcNow
                    };

                    _context.PaymentTransactions.Add(paymentTransaction);
                    await _context.SaveChangesAsync();

                    await dbTransaction.CommitAsync();
                }
                catch
                {
                    await dbTransaction.RollbackAsync();
                    throw;
                }
            }

            // Bước 2: Tạo liên kết thanh toán PayOS.
            try
            {
                var payosTimer = System.Diagnostics.Stopwatch.StartNew();
                var paymentLink =
                    await _bookingPaymentService.CreatePaymentLinkAsync(
                        paymentTransaction.PayOSOrderCode!.Value,
                        depositAmount,
                        $"Coc ban {reservation.Id}",
                        returnUrl,
                        cancelUrl);
                payosTimer.Stop();
                _logger.LogInformation("PayOS create deposit link took {ElapsedMs} ms for reservation {ReservationId}",
                    payosTimer.ElapsedMilliseconds, reservation.Id);

                // Chỉ khai báo json, document và root một lần.
                var json = System.Text.Json.JsonSerializer
                    .Serialize(paymentLink);

                using (var document =
    System.Text.Json.JsonDocument.Parse(json))
                {
                    var root = document.RootElement;

                    System.Text.Json.JsonElement checkoutProperty;
                    if (root.TryGetProperty("checkoutUrl", out checkoutProperty))
                    {
                        paymentTransaction.CheckoutUrl =
                            checkoutProperty.ValueKind == System.Text.Json.JsonValueKind.String
                                ? checkoutProperty.GetString()
                                : null;
                    }
                    else
                    {
                        paymentTransaction.CheckoutUrl = null;
                    }

                    System.Text.Json.JsonElement qrProperty;
                    if (root.TryGetProperty("qrCode", out qrProperty))
                    {
                        paymentTransaction.QrCode =
                            qrProperty.ValueKind == System.Text.Json.JsonValueKind.String
                                ? qrProperty.GetString()
                                : null;
                    }
                    else
                    {
                        paymentTransaction.QrCode = null;
                    }
                }

                if (string.IsNullOrWhiteSpace(
                    paymentTransaction.CheckoutUrl))
                {
                    throw new InvalidOperationException(
                        "PayOS không trả về checkoutUrl.");
                }

                await _context.SaveChangesAsync();

                return CreatedAtAction(
                    nameof(GetReservationById),
                    new { id = reservation.Id },
                    new
                    {
                        message = "Đã tạo đặt bàn. Vui lòng thanh toán tiền cọc.",
                        reservationId = reservation.Id,
                        reservationStatus = reservation.Status,
                        payment = new
                        {
                            paymentTransaction.Id,
                            paymentTransaction.Amount,
                            paymentTransaction.Status,
                            paymentTransaction.PayOSOrderCode,
                            paymentTransaction.CheckoutUrl,
                            paymentTransaction.QrCode,
                            paymentTransaction.ExpiresAt
                        }
                    });
            }
            catch (Exception)
            {
                paymentTransaction.Status = "Failed";
                paymentTransaction.Notes =
                    "Không thể tạo liên kết thanh toán PayOS.";

                reservation.Status = "Cancelled";

                await _context.SaveChangesAsync();

                return StatusCode(502, new
                {
                    message =
                        "Không thể tạo liên kết thanh toán. Vui lòng đặt bàn lại."
                });
            }
        }

        // POST: api/Reservations/CheckIn/1
        [Authorize(Roles = "Admin,Receptionist")]
        [HttpPost("CheckIn/{id:int}")]
        public async Task<IActionResult> CheckIn(int id)
        {
            if (id <= 0)
                return BadRequest(new
                {
                    message = "ID lượt đặt bàn không hợp lệ"
                });

            var checkInTimer = System.Diagnostics.Stopwatch.StartNew();
            long lastCheckpointMs = 0;
            void LogStep(string step)
            {
                var elapsed = checkInTimer.ElapsedMilliseconds;
                _logger.LogInformation(
                    "CheckIn reservation {ReservationId}: {Step} took {StepMs} ms (total {TotalMs} ms)",
                    id, step, elapsed - lastCheckpointMs, elapsed);
                lastCheckpointMs = elapsed;
            }

            // Giữ Serializable để hai yêu cầu check-in đồng thời không tạo phiên trùng.
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);
            LogStep("BeginTransaction (including SQL lock wait)");

            try
            {
                var reservation = await _context.Reservations
                    .FirstOrDefaultAsync(r => r.Id == id);

                LogStep("Load reservation");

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

                LogStep("Check closure");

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

                LogStep("Load table");

                if (table == null)
                {
                    await transaction.RollbackAsync();
                    return BadRequest(new
                    {
                        message = "Không tìm thấy bàn của lượt đặt"
                    });
                }

                if (!table.IsActive)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Bàn đã ngừng hoạt động, không thể check-in"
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

                LogStep("Check reservation active session");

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

                LogStep("Check table active session");

                if (tableHasActiveSession)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Bàn này đang có phiên dùng bữa hoạt động"
                    });
                }

                // Dùng khoảng ngày [start, end) thay cho .Date trên cột SQL.
                // Điều này giúp SQL Server có thể sử dụng index theo ngày giờ.
                var startOfDay = reservation.ReservationDateTime.Date;
                var endOfDay = startOfDay.AddDays(1);
                var tableHasConflictingReservation =
                    await _context.Reservations.AnyAsync(r =>
                        r.Id != reservation.Id &&
                        r.RestaurantTableId == table.Id &&
                        r.DinnerSlotId == reservation.DinnerSlotId &&
                        r.ReservationDateTime >= startOfDay &&
                        r.ReservationDateTime < endOfDay &&
                        (r.Status == "Pending" ||
                         r.Status == "Confirmed" ||
                         r.Status == "CheckedIn"));

                LogStep("Check conflicting reservation");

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
                LogStep("SaveChanges");
                await transaction.CommitAsync();
                LogStep("Commit");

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
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "CheckIn reservation {ReservationId} failed after {ElapsedMs} ms",
                    id, checkInTimer.ElapsedMilliseconds);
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
                return BadRequest(new
                {
                    message = "ID lượt đặt bàn không hợp lệ"
                });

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
                var depositPaid = await _context.PaymentTransactions
    .AnyAsync(t =>
        t.ReservationId == reservation.Id &&
        t.TransactionType == "Payment" &&
        t.PaymentMethod == "BankTransfer" &&
        t.Status == "Succeeded");

                if (!depositPaid)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Chưa thanh toán tiền cọc. Không thể xác nhận đặt bàn."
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
                        s.Id == reservation.DinnerSlotId &&
                        s.IsActive);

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

                var totalCapacity = await GetTotalCapacityAsync();

                if (totalCapacity == 0)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Nhà hàng hiện chưa có bàn hoạt động"
                    });
                }

                var reservedGuests = await GetReservedGuestsAsync(
                    reservation.DinnerSlotId,
                    startOfDay,
                    endOfDay,
                    reservation.Id);

                if (reservedGuests + reservation.GuestCount > totalCapacity)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Không đủ sức chứa để xác nhận lượt đặt bàn",
                        capacity = totalCapacity,
                        reservedGuests,
                        requestedGuests = reservation.GuestCount,
                        remainingCapacity = Math.Max(
                            0, totalCapacity - reservedGuests)
                    });
                }

                reservation.Status = "Confirmed";

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Xác nhận đặt bàn thành công",
                    reservationId = reservation.Id,
                    status = reservation.Status,
                    capacity = totalCapacity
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
            {
                return BadRequest(new
                {
                    message = "ID lượt đặt bàn không hợp lệ"
                });
            }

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

                // Khách hàng chỉ được hủy lượt đặt của chính mình.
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

                // Chỉ cho phép hủy khi đang chờ hoặc đã xác nhận.
                if (reservation.Status != "Pending" &&
                    reservation.Status != "Confirmed")
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message =
                            "Chỉ được hủy lượt đặt bàn đang chờ xác nhận hoặc đã xác nhận"
                    });
                }

                // Tìm các giao dịch thanh toán cọc đang chờ.
                var pendingPayments = await _context.PaymentTransactions
                    .Where(t =>
                        t.ReservationId == reservation.Id &&
                        t.TransactionType == "Payment" &&
                        t.PaymentMethod == "BankTransfer" &&
                        t.Status == "Pending")
                    .ToListAsync();

                foreach (var payment in pendingPayments)
                {
                    payment.Status = "Failed";
                    payment.Notes =
                        "Đặt bàn đã bị hủy trước khi thanh toán hoàn tất.";
                }

                // Cập nhật trạng thái đặt bàn.
                reservation.Status = "Cancelled";

                // Cập nhật trạng thái bàn nếu bàn đang được đánh dấu Reserved.
                if (reservation.RestaurantTableId.HasValue)
                {
                    var table = await _context.RestaurantTables
                        .FirstOrDefaultAsync(t =>
                            t.Id == reservation.RestaurantTableId.Value);

                    if (table != null && table.Status == "Reserved")
                    {
                        var hasActiveSession =
                            await _context.DiningSessions.AnyAsync(s =>
                                s.RestaurantTableId == table.Id &&
                                s.Status == "Active");

                        var hasOtherReservation =
                            await _context.Reservations.AnyAsync(r =>
                                r.Id != reservation.Id &&
                                r.RestaurantTableId == table.Id &&
                                r.ReservationDateTime.Date ==
                                    reservation.ReservationDateTime.Date &&
                                r.DinnerSlotId == reservation.DinnerSlotId &&
                                ActiveReservationStatuses.Contains(r.Status));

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
                    reservationStatus = reservation.Status,
                    cancelledPendingPayments = pendingPayments.Count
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
                return BadRequest(new
                {
                    message = "ID phiên dùng bữa không hợp lệ"
                });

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

                // Không cho kết thúc phiên từ API cũ khi chưa thanh toán.
                // Tránh làm mất nút thanh toán và giải phóng bàn quá sớm.
                var paidInvoiceExists = await _context.Invoices
                    .AnyAsync(i => i.DiningSessionId == session.Id && i.PaymentStatus == "Paid");
                if (!paidInvoiceExists)
                {
                    await transaction.RollbackAsync();
                    return Conflict(new
                    {
                        message = "Chưa có hóa đơn đã thanh toán. Hãy dùng chức năng Thanh toán tại Reception."
                    });
                }

                session.Status = "Completed";
                session.EndedAt = DateTime.UtcNow;

                var hasOtherActiveSession =
                    await _context.DiningSessions.AnyAsync(s =>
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
