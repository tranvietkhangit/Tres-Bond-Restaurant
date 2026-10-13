
using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class RestaurantTablesController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public RestaurantTablesController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/RestaurantTables/GetAllTables
        [HttpGet("GetAllTables")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> GetAllTables()
        {
            var tables = await _context.RestaurantTables
                .AsNoTracking()
                .OrderBy(t => t.TableName)
                .ToListAsync();

            return Ok(tables);
        }

        // GET: api/RestaurantTables/GetTableById/1
        [HttpGet("GetTableById/{id:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> GetTableById(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID bàn ăn không hợp lệ"
                });
            }

            var table = await _context.RestaurantTables
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == id);

            if (table == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy bàn ăn"
                });
            }

            return Ok(table);
        }

        // POST: api/RestaurantTables/AddTable
        [HttpPost("AddTable")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AddTable(
            [FromBody] RestaurantTable table)
        {
            var tableName = table.TableName?.Trim();

            if (string.IsNullOrWhiteSpace(tableName))
            {
                return BadRequest(new
                {
                    message = "Tên bàn không được để trống"
                });
            }

            if (tableName.Length > 50)
            {
                return BadRequest(new
                {
                    message = "Tên bàn không được vượt quá 50 ký tự"
                });
            }

            if (table.Capacity < 1 || table.Capacity > 12)
            {
                return BadRequest(new
                {
                    message = "Sức chứa phải từ 1 đến 12 người"
                });
            }

            var nameExists = await _context.RestaurantTables
                .AnyAsync(t => t.TableName == tableName);

            if (nameExists)
            {
                return Conflict(new
                {
                    message = "Tên bàn đã tồn tại"
                });
            }

            var newTable = new RestaurantTable
            {
                TableName = tableName,
                Capacity = table.Capacity,
                Status = "Available"
            };

            _context.RestaurantTables.Add(newTable);
            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetTableById),
                new { id = newTable.Id },
                newTable);
        }
        // POST: api/RestaurantTables/AssignTable
        // Body: { "reservationId": 1, "tableId": 2 }
        [HttpPost("AssignTable")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> AssignTable(
            [FromBody] AssignTableRequest request)
        {
            if (request.ReservationId <= 0 || request.TableId <= 0)
            {
                return BadRequest(new
                {
                    message = "ReservationId và TableId phải lớn hơn 0"
                });
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var reservation = await _context.Reservations
                    .FirstOrDefaultAsync(r =>
                        r.Id == request.ReservationId);

                if (reservation == null)
                {
                    await transaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Không tìm thấy lượt đặt bàn"
                    });
                }

                if (reservation.Status != "Pending" &&
                    reservation.Status != "Confirmed")
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Chỉ có thể phân bàn cho lượt đặt đang chờ xác nhận hoặc đã xác nhận"
                    });
                }

                var table = await _context.RestaurantTables
                    .FirstOrDefaultAsync(t => t.Id == request.TableId);

                if (table == null)
                {
                    await transaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Không tìm thấy bàn ăn"
                    });
                }

                if (table.Capacity < reservation.GuestCount)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Sức chứa bàn không đủ cho số lượng khách",
                        guestCount = reservation.GuestCount,
                        capacity = table.Capacity
                    });
                }

                if (table.Status == "Occupied")
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Không thể phân bàn đang có khách dùng bữa"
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
                        message = "Bàn đang có phiên dùng bữa hoạt động"
                    });
                }
                var conflictingReservation =
                    await _context.Reservations.AnyAsync(r =>
                        r.Id != reservation.Id &&
                        r.RestaurantTableId == table.Id &&
                        r.DinnerSlotId == reservation.DinnerSlotId &&
                        r.ReservationDateTime.Date ==
                            reservation.ReservationDateTime.Date &&
                        (r.Status == "Pending" ||
                         r.Status == "Confirmed" ||
                         r.Status == "CheckedIn"));

                if (conflictingReservation)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Bàn đã được phân cho lượt đặt khác trong cùng khung giờ"
                    });
                }
                if (reservation.RestaurantTableId.HasValue &&
                    reservation.RestaurantTableId.Value != table.Id)
                {
                    var oldTable = await _context.RestaurantTables
                        .FirstOrDefaultAsync(t =>
                            t.Id == reservation.RestaurantTableId.Value);

                    if (oldTable != null)
                    {
                        var oldTableHasActiveSession =
                            await _context.DiningSessions.AnyAsync(s =>
                                s.RestaurantTableId == oldTable.Id &&
                                s.Status == "Active");

                        var oldTableHasOtherReservations =
                            await _context.Reservations.AnyAsync(r =>
                                r.Id != reservation.Id &&
                                r.RestaurantTableId == oldTable.Id &&
                                r.ReservationDateTime.Date ==
                                    reservation.ReservationDateTime.Date &&
                                r.DinnerSlotId == reservation.DinnerSlotId &&
                                (r.Status == "Pending" ||
                                 r.Status == "Confirmed" ||
                                 r.Status == "CheckedIn"));

                        if (!oldTableHasActiveSession &&
                            !oldTableHasOtherReservations &&
                            oldTable.Status == "Reserved")
                        {
                            oldTable.Status = "Available";
                        }
                    }
                }

                reservation.RestaurantTableId = table.Id;
                // Khong danh dau Reserved tren ban vat ly cho lich dat tuong lai.
                // Lich dat da duoc kiem tra theo ngay va DinnerSlotId.

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Phân bàn thành công",
                    reservationId = reservation.Id,
                    reservationStatus = reservation.Status,
                    tableId = table.Id,
                    tableName = table.TableName,
                    tableCapacity = table.Capacity,
                    tableStatus = table.Status
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
        // PUT: api/RestaurantTables/UpdateTable/1
        [HttpPut("UpdateTable/{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateTable(
            int id,
            [FromBody] RestaurantTable updatedTable)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID bàn ăn không hợp lệ"
                });
            }

            if (id != updatedTable.Id)
            {
                return BadRequest(new
                {
                    message = "ID trên URL không khớp với ID trong dữ liệu"
                });
            }

            var tableName = updatedTable.TableName?.Trim();

            if (string.IsNullOrWhiteSpace(tableName))
            {
                return BadRequest(new
                {
                    message = "Tên bàn không được để trống"
                });
            }

            if (tableName.Length > 50)
            {
                return BadRequest(new
                {
                    message = "Tên bàn không được vượt quá 50 ký tự"
                });
            }

            if (updatedTable.Capacity < 1 ||
                updatedTable.Capacity > 12)
            {
                return BadRequest(new
                {
                    message = "Sức chứa phải từ 1 đến 12 người"
                });
            }

            var table = await _context.RestaurantTables
                .FirstOrDefaultAsync(t => t.Id == id);

            if (table == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy bàn ăn"
                });
            }

            var nameExists = await _context.RestaurantTables
                .AnyAsync(t =>
                    t.Id != id &&
                    t.TableName == tableName);

            if (nameExists)
            {
                return Conflict(new
                {
                    message = "Tên bàn đã được sử dụng bởi bàn khác"
                });
            }
            var activeGuestCount = await _context.DiningSessions
                .Where(s =>
                    s.RestaurantTableId == id &&
                    s.Status == "Active")
                .SelectMany(s => _context.Reservations
                    .Where(r => r.Id == s.ReservationId)
                    .Select(r => (int?)r.GuestCount))
                .SumAsync() ?? 0;
            var assignedReservations = await _context.Reservations
                .Where(r =>
                    r.RestaurantTableId == id &&
                    (r.Status == "Pending" ||
                     r.Status == "Confirmed" ||
                     r.Status == "CheckedIn"))
                .Select(r => (int?)r.GuestCount)
                .ToListAsync();

            if (activeGuestCount > updatedTable.Capacity ||
                assignedReservations.Any(g =>
                    g.HasValue && g.Value > updatedTable.Capacity))
            {
                return Conflict(new
                {
                    message = "Không thể giảm sức chứa vì bàn đang có phiên dùng bữa hoặc lượt đặt vượt quá sức chứa mới"
                });
            }

            table.TableName = tableName;
            table.Capacity = updatedTable.Capacity;
            await _context.SaveChangesAsync();

            return NoContent();
        }
        public sealed class BulkTableRow
        {
            public int Id { get; set; }
            public int Capacity { get; set; }
            public bool IsActive { get; set; }
            public decimal? DepositAmount { get; set; }
        }

        // One transaction for all tables; no partial save.
        [HttpPut("BulkUpdateTables")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> BulkUpdateTables([FromBody] List<BulkTableRow> changes)
        {
            if (changes == null || changes.Count == 0 || changes.Select(x => x.Id).Distinct().Count() != changes.Count ||
                changes.Any(x => x.Id <= 0 || x.Capacity < 1 || x.Capacity > 12 ||
                    (x.DepositAmount.HasValue && (x.DepositAmount < 1000 || x.DepositAmount > 100000000 ||
                    x.DepositAmount != decimal.Truncate(x.DepositAmount.Value)))))
                return BadRequest(new { message = "Dữ liệu bàn hoặc tiền cọc không hợp lệ (cọc tối thiểu 1.000đ)." });

            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var ids = changes.Select(x => x.Id).ToList();
            var tables = await _context.RestaurantTables.Where(x => ids.Contains(x.Id)).ToListAsync();
            if (tables.Count != changes.Count) return NotFound(new { message = "Có bàn không tồn tại." });
            foreach (var item in changes)
            {
                var table = tables.First(x => x.Id == item.Id);
                var bookedGuests = await _context.Reservations
                    .Where(r => r.RestaurantTableId == item.Id &&
                        (r.Status == "Pending" || r.Status == "Confirmed" || r.Status == "CheckedIn"))
                    .Select(r => r.GuestCount).ToListAsync();
                if (bookedGuests.Any(n => n > item.Capacity))
                    return Conflict(new { message = $"Không thể giảm sức chứa bàn {table.TableName} vì có lượt đặt vượt sức chứa." });
                table.Capacity = item.Capacity;
                table.IsActive = item.IsActive;
                table.DepositAmount = item.DepositAmount;
            }
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = "Đã lưu tất cả bàn." });
        }

        // DELETE: api/RestaurantTables/DeleteTable/1
        [HttpDelete("DeleteTable/{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteTable(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID bàn ăn không hợp lệ"
                });
            }

            var table = await _context.RestaurantTables
                .FirstOrDefaultAsync(t => t.Id == id);

            if (table == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy bàn ăn"
                });
            }

            var hasReservations = await _context.Reservations
                .AnyAsync(r => r.RestaurantTableId == id);

            if (hasReservations)
            {
                return Conflict(new
                {
                    message = "Không thể xóa bàn đã được tham chiếu bởi lịch sử đặt bàn. Hãy giữ lại bàn để bảo toàn dữ liệu lịch sử."
                });
            }

            var hasDiningSessions = await _context.DiningSessions
                .AnyAsync(s => s.RestaurantTableId == id);

            if (hasDiningSessions)
            {
                return Conflict(new
                {
                    message = "Không thể xóa bàn đã có lịch sử phiên dùng bữa"
                });
            }

            _context.RestaurantTables.Remove(table);
            await _context.SaveChangesAsync();

            return NoContent();
        }
        // GET: api/RestaurantTables/GetFloorPlan
        [HttpGet("GetFloorPlan")]
        [AllowAnonymous]
        public async Task<IActionResult> GetFloorPlan()
        {
            var tables = await _context.RestaurantTables
                .AsNoTracking()
                .OrderBy(t => t.Id)
                .Select(t => new
                {
                    t.Id,
                    t.TableName,
                    t.Capacity,
                    t.PositionX,
                    t.PositionY,
                    t.Shape,
                    t.DisplaySize
                })
                .ToListAsync();

            return Ok(tables);
        }

        // PUT: api/RestaurantTables/UpdateFloorPlan
        [HttpPut("UpdateFloorPlan")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateFloorPlan(
            [FromBody] List<TableLayoutUpdateRequest> requests)
        {
            if (requests == null || requests.Count == 0)
            {
                return BadRequest(new
                {
                    message = "Danh sách bố cục bàn không được để trống"
                });
            }

            if (requests.Select(x => x.TableId).Distinct().Count()
                != requests.Count)
            {
                return BadRequest(new
                {
                    message = "Danh sách chứa bàn bị trùng"
                });
            }

            foreach (var request in requests)
            {
                if (request.TableId <= 0)
                {
                    return BadRequest(new
                    {
                        message = "TableId phải lớn hơn 0"
                    });
                }

                if (request.PositionX < 0 || request.PositionX > 100 ||
                    request.PositionY < 0 || request.PositionY > 100)
                {
                    return BadRequest(new
                    {
                        message = "PositionX và PositionY phải nằm trong khoảng 0 đến 100",
                        tableId = request.TableId
                    });
                }

                if (request.Shape != "Circle" &&
                    request.Shape != "Rectangle")
                {
                    return BadRequest(new
                    {
                        message = "Shape chỉ chấp nhận Circle hoặc Rectangle",
                        tableId = request.TableId
                    });
                }

                if (request.DisplaySize < 40 ||
                    request.DisplaySize > 200)
                {
                    return BadRequest(new
                    {
                        message = "DisplaySize phải nằm trong khoảng 40 đến 200",
                        tableId = request.TableId
                    });
                }
            }

            var tableIds = requests.Select(x => x.TableId).ToList();

            var tables = await _context.RestaurantTables
                .Where(t => tableIds.Contains(t.Id))
                .ToListAsync();

            if (tables.Count != requests.Count)
            {
                return BadRequest(new
                {
                    message = "Một hoặc nhiều bàn không tồn tại"
                });
            }

            foreach (var request in requests)
            {
                var table = tables.First(t => t.Id == request.TableId);

                table.PositionX = request.PositionX;
                table.PositionY = request.PositionY;
                table.Shape = request.Shape;
                table.DisplaySize = request.DisplaySize;
            }

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Lưu bố cục sơ đồ bàn thành công",
                updatedCount = tables.Count
            });
        }
    }

    public class AssignTableRequest
    {
        public int ReservationId { get; set; }
        public int TableId { get; set; }
    }
}
