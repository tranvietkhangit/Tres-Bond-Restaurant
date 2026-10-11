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
    [Authorize]
    public class InvoicesController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public InvoicesController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/Invoices/GetInvoiceById/1
        [HttpGet("GetInvoiceById/{id:int}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetInvoiceById(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID hóa đơn không hợp lệ"
                });
            }

            var invoice = await _context.Invoices
                .AsNoTracking()
                .Include(i => i.InvoiceDetails)
                .Include(i => i.DiningSession)
                .FirstOrDefaultAsync(i => i.Id == id);

            if (invoice == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy hóa đơn"
                });
            }

            // Khách hàng chỉ xem được hóa đơn của mình.
            if (User.IsInRole("Customer"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

                if (string.IsNullOrEmpty(userId) ||
                    invoice.DiningSession == null ||
                    invoice.DiningSession.UserId != userId)
                {
                    return Forbid();
                }
            }

            return Ok(new
            {
                invoice.Id,
                invoice.DiningSessionId,
                invoice.CreatedAt,
                invoice.Subtotal,
                invoice.PaymentStatus,
                invoice.PaymentMethod,
                invoice.PaidAt,
                SessionStatus = invoice.DiningSession?.Status,
                Items = invoice.InvoiceDetails.Select(d => new
                {
                    d.Id,
                    d.OrderDetailId,
                    d.MenuName,
                    d.Quantity,
                    d.UnitPrice,
                    d.Subtotal
                })
            });
        }

        // GET: api/Invoices/GetInvoiceByDiningSession/1
        [HttpGet("GetInvoiceByDiningSession/{diningSessionId:int}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetInvoiceByDiningSession(
            int diningSessionId)
        {
            if (diningSessionId <= 0)
            {
                return BadRequest(new
                {
                    message = "ID phiên dùng bữa không hợp lệ"
                });
            }

            var session = await _context.DiningSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == diningSessionId);

            if (session == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            if (User.IsInRole("Customer"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

                if (string.IsNullOrEmpty(userId) ||
                    session.UserId != userId)
                {
                    return Forbid();
                }
            }

            var invoice = await _context.Invoices
                .AsNoTracking()
                .Include(i => i.InvoiceDetails)
                .FirstOrDefaultAsync(
                    i => i.DiningSessionId == diningSessionId);

            if (invoice == null)
            {
                return NotFound(new
                {
                    message = "Phiên dùng bữa này chưa có hóa đơn"
                });
            }

            return Ok(new
            {
                invoice.Id,
                invoice.DiningSessionId,
                invoice.CreatedAt,
                invoice.Subtotal,
                invoice.PaymentStatus,
                invoice.PaymentMethod,
                invoice.PaidAt,
                Items = invoice.InvoiceDetails.Select(d => new
                {
                    d.MenuName,
                    d.Quantity,
                    d.UnitPrice,
                    d.Subtotal
                })
            });
        }

        // POST: api/Invoices/CreateInvoice
        [HttpPost("CreateInvoice")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> CreateInvoice(
            [FromBody] CreateInvoiceRequest request)
        {
            if (request.DiningSessionId <= 0)
            {
                return BadRequest(new
                {
                    message = "ID phiên dùng bữa không hợp lệ"
                });
            }

            // Serializable giúp hạn chế hai yêu cầu đồng thời
            // cùng tạo hóa đơn cho một phiên.
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var session = await _context.DiningSessions
                    .FirstOrDefaultAsync(
                        s => s.Id == request.DiningSessionId);

                if (session == null)
                {
                    await transaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Không tìm thấy phiên dùng bữa"
                    });
                }

                if (session.Status != "Completed")
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message =
                            "Chỉ được lập hóa đơn khi phiên dùng bữa đã kết thúc"
                    });
                }

                var existingInvoice = await _context.Invoices
                    .AnyAsync(i => i.DiningSessionId == session.Id);

                if (existingInvoice)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "Phiên dùng bữa này đã có hóa đơn"
                    });
                }

                var orders = await _context.Orders
                    .Include(o => o.OrderDetails)
                        .ThenInclude(d => d.Menu)
                    .Where(o => o.DiningSessionId == session.Id)
                    .ToListAsync();

                if (orders.Count == 0)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Phiên dùng bữa chưa có đơn gọi món"
                    });
                }

                // Không lập hóa đơn khi còn đơn đang xử lý.
                var unfinishedOrder = orders.FirstOrDefault(
                    o => o.Status == "Pending" ||
                         o.Status == "Preparing");

                if (unfinishedOrder != null)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message =
                            "Vẫn còn đơn gọi món chưa được phục vụ hoặc hủy"
                    });
                }

                // Chỉ tính tiền các món thuộc đơn đã phục vụ.
                var servedDetails = orders
                    .Where(o => o.Status == "Served")
                    .SelectMany(o => o.OrderDetails)
                    .ToList();

                if (servedDetails.Count == 0)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message =
                            "Không có món nào được phục vụ để lập hóa đơn"
                    });
                }

                var invoice = new Invoice
                {
                    DiningSessionId = session.Id,
                    CreatedAt = DateTime.UtcNow,
                    PaymentStatus = "Unpaid",

                    InvoiceDetails = servedDetails.Select(d =>
                        new InvoiceDetail
                        {
                            OrderDetailId = d.Id,
                            MenuName = d.Menu?.Name ?? "Món ăn",
                            Quantity = d.Quantity,
                            UnitPrice = d.UnitPrice,
                            Subtotal = d.Quantity * d.UnitPrice
                        }).ToList()
                };

                invoice.Subtotal = invoice.InvoiceDetails
                    .Sum(d => d.Subtotal);

                _context.Invoices.Add(invoice);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return CreatedAtAction(
                    nameof(GetInvoiceById),
                    new { id = invoice.Id },
                    new
                    {
                        message = "Lập hóa đơn thành công",
                        invoiceId = invoice.Id,
                        invoice.DiningSessionId,
                        invoice.CreatedAt,
                        invoice.Subtotal,
                        invoice.PaymentStatus,
                        Items = invoice.InvoiceDetails.Select(d => new
                        {
                            d.MenuName,
                            d.Quantity,
                            d.UnitPrice,
                            d.Subtotal
                        })
                    });
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message =
                        "Không thể tạo hóa đơn. Vui lòng kiểm tra xem hóa đơn đã tồn tại chưa."
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // PUT: api/Invoices/PayInvoice/1
        // Chỉ nhân viên được phép ghi nhận thanh toán.
        [HttpPut("PayInvoice/{id:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> PayInvoice(
            int id,
            [FromBody] PayInvoiceRequest request)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID hóa đơn không hợp lệ"
                });
            }

            if (string.IsNullOrWhiteSpace(request.PaymentMethod))
            {
                return BadRequest(new
                {
                    message = "Vui lòng chọn phương thức thanh toán"
                });
            }

            var paymentMethod = request.PaymentMethod.Trim();

            if (paymentMethod != "Cash" &&
                paymentMethod != "BankTransfer")
            {
                return BadRequest(new
                {
                    message =
                        "Phương thức thanh toán chỉ được là Cash hoặc BankTransfer"
                });
            }

            var invoice = await _context.Invoices
                .FirstOrDefaultAsync(i => i.Id == id);

            if (invoice == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy hóa đơn"
                });
            }

            if (invoice.PaymentStatus != "Unpaid")
            {
                return Conflict(new
                {
                    message =
                        "Hóa đơn không ở trạng thái chưa thanh toán"
                });
            }

            // Lưu ý:
            // Endpoint này ghi nhận thanh toán đã được xác minh.
            // Với BankTransfer, nhân viên phải xác minh giao dịch
            // thực tế trước khi gọi API này.

            invoice.PaymentStatus = "Paid";
            invoice.PaymentMethod = paymentMethod;
            invoice.PaidAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Ghi nhận thanh toán hóa đơn thành công",
                invoiceId = invoice.Id,
                invoice.Subtotal,
                invoice.PaymentStatus,
                invoice.PaymentMethod,
                invoice.PaidAt
            });
        }
    }

    public class CreateInvoiceRequest
    {
        [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
        public int DiningSessionId { get; set; }
    }

    public class PayInvoiceRequest
    {
        [System.ComponentModel.DataAnnotations.Required]
        public string PaymentMethod { get; set; } = string.Empty;
    }
}