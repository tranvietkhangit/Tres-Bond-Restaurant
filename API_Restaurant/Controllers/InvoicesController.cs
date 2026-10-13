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
        private readonly API_Restaurant.Services.InvoiceReceiptService _receipt;

        public InvoicesController(RestaurantDbContext context,
            API_Restaurant.Services.InvoiceReceiptService receipt)
        {
            _context = context;
            _receipt = receipt;
        }

        // Thao tác thủ công khi SMTP lỗi hoặc khách cần gửi lại.
        // Chỉ gửi biên nhận của hóa đơn đã thanh toán.
        [HttpPost("SendReceipt/{invoiceId:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> SendReceipt(int invoiceId)
        {
            var paid = await _context.Invoices.AsNoTracking()
                .AnyAsync(i => i.Id == invoiceId && i.PaymentStatus == "Paid");
            if (!paid) return Conflict(new { message = "Hóa đơn chưa được thanh toán." });
            var sent = await _receipt.SendPaidReceiptAsync(invoiceId);
            return sent ? Ok(new { message = "Đã gửi biên nhận tới email khách hàng." })
                : StatusCode(502, new { message = "Không gửi được biên nhận. Kiểm tra email liên hệ và cấu hình SMTP." });
        }

        // Read-only checkout preview. Deposit is counted only after PayOS confirmation.
        [HttpGet("PreviewCheckout/{diningSessionId:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> PreviewCheckout(int diningSessionId)
        {
            var session = await _context.DiningSessions.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == diningSessionId);
            if (session == null) return NotFound(new { message = "Không tìm thấy phiên dùng bữa." });

            var served = await _context.Orders.AsNoTracking()
                .Where(o => o.DiningSessionId == diningSessionId && o.Status == "Served")
                .SelectMany(o => o.OrderDetails.Select(d => new {
                    d.MenuId,
                    Name = d.Menu != null ? d.Menu.Name : "Món ăn",
                    d.Quantity,
                    d.UnitPrice,
                    Total = d.Quantity * d.UnitPrice
                })).ToListAsync();
            var unfinished = await _context.Orders.AsNoTracking()
                .CountAsync(o => o.DiningSessionId == diningSessionId &&
                    (o.Status == "Pending" || o.Status == "Preparing"));
            var subtotal = served.Sum(x => x.Total);
            var deposit = session.ReservationId.HasValue
                ? await _context.PaymentTransactions.AsNoTracking()
                    .Where(t => t.ReservationId == session.ReservationId &&
                        t.TransactionType == "Payment" && t.Status == "Succeeded")
                    .SumAsync(t => (decimal?)t.Amount) ?? 0m
                : 0m;
            var invoice = await _context.Invoices.AsNoTracking()
                .Where(i => i.DiningSessionId == diningSessionId)
                .Select(i => new { i.Id, i.PaymentStatus, i.PaymentMethod })
                .FirstOrDefaultAsync();
            return Ok(new
            {
                diningSessionId,
                session.ReservationId,
                session.Status,
                items = served,
                subtotal,
                depositApplied = Math.Min(subtotal, deposit),
                amountDue = Math.Max(0m, subtotal - deposit),
                unusedDeposit = Math.Max(0m, deposit - subtotal),
                unfinishedOrders = unfinished,
                invoice
            });
        }

        // Reception cash checkout: compute due on the server and finalize atomically.
        // Does not accept an amount from the browser.
        [HttpPost("CheckoutCash/{diningSessionId:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> CheckoutCash(int diningSessionId)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var session = await _context.DiningSessions.FirstOrDefaultAsync(s => s.Id == diningSessionId);
            if (session == null) return NotFound(new { message = "Không tìm thấy phiên dùng bữa." });
            if (session.Status != "Active") return Conflict(new { message = "Phiên dùng bữa không còn hoạt động." });
            if (await _context.Invoices.AnyAsync(i => i.DiningSessionId == diningSessionId))
                return Conflict(new { message = "Phiên dùng bữa đã có hóa đơn. Vui lòng đối soát." });

            var orders = await _context.Orders.Include(o => o.OrderDetails)
                .ThenInclude(d => d.Menu).Where(o => o.DiningSessionId == diningSessionId).ToListAsync();
            if (orders.Any(o => o.Status == "Pending" || o.Status == "Preparing"))
                return Conflict(new { message = "Vẫn còn món chưa phục vụ hoặc hủy." });
            var details = orders.Where(o => o.Status == "Served")
                .SelectMany(o => o.OrderDetails).ToList();
            if (details.Count == 0) return BadRequest(new { message = "Chưa có món đã phục vụ." });
            var subtotal = details.Sum(d => d.Quantity * d.UnitPrice);
            var deposit = session.ReservationId.HasValue
                ? await _context.PaymentTransactions.Where(p => p.ReservationId == session.ReservationId &&
                    p.TransactionType == "Payment" && p.Status == "Succeeded")
                    .SumAsync(p => (decimal?)p.Amount) ?? 0m : 0m;
            if (deposit > subtotal)
                return Conflict(new { message = "Tiền cọc lớn hơn tiền món; cần đối soát hoàn cọc trước khi kết thúc." });
            var due = subtotal - deposit;
            var now = DateTime.UtcNow;
            var invoice = new Invoice
            {
                DiningSessionId = diningSessionId,
                CreatedAt = now,
                Subtotal = subtotal,
                PaymentStatus = "Paid",
                PaymentMethod = "Cash",
                PaidAt = now,
                InvoiceDetails = details.Select(d => new InvoiceDetail
                {
                    OrderDetailId = d.Id,
                    MenuName = d.Menu?.Name ?? "Món ăn",
                    Quantity = d.Quantity,
                    UnitPrice = d.UnitPrice,
                    Subtotal = d.Quantity * d.UnitPrice
                }).ToList()
            };
            _context.Invoices.Add(invoice);
            await _context.SaveChangesAsync();
            if (due > 0) _context.PaymentTransactions.Add(new PaymentTransaction
            {
                InvoiceId = invoice.Id,
                TransactionType = "Payment",
                PaymentMethod = "Cash",
                Amount = due,
                Status = "Succeeded",
                CreatedAt = now,
                CompletedAt = now,
                Notes = "Thanh toán tiền mặt cuối bữa (đã trừ cọc)."
            });
            session.Status = "Completed";
            session.EndedAt = now;
            var table = await _context.RestaurantTables.FirstOrDefaultAsync(t => t.Id == session.RestaurantTableId);
            if (table != null)
            {
                var other = await _context.DiningSessions.AnyAsync(x => x.RestaurantTableId == table.Id && x.Id != session.Id && x.Status == "Active");
                var upcoming = await _context.Reservations.AnyAsync(r => r.RestaurantTableId == table.Id &&
                    r.ReservationDateTime > DateTime.Now && (r.Status == "Pending" || r.Status == "Confirmed"));
                table.Status = other ? "Occupied" : upcoming ? "Reserved" : "Available";
            }
            if (session.ReservationId.HasValue)
            {
                var reservation = await _context.Reservations.FirstOrDefaultAsync(r => r.Id == session.ReservationId.Value);
                if (reservation != null) reservation.Status = "Completed";
            }
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            var receiptSent = await _receipt.SendPaidReceiptAsync(invoice.Id);
            return Ok(new
            {
                receiptSent,
                message = "Đã thu tiền mặt và kết thúc phiên dùng bữa.",
                invoiceId = invoice.Id,
                subtotal,
                depositApplied = deposit,
                amountCollected = due
            });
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
                    message = "ID hóa đơn không hợp lệ."
                });
            }

            if (request == null ||
                string.IsNullOrWhiteSpace(request.PaymentMethod))
            {
                return BadRequest(new
                {
                    message = "Vui lòng chọn phương thức thanh toán."
                });
            }

            var paymentMethod = request.PaymentMethod.Trim();

            // Chuyển khoản phải được xác minh qua PayOS webhook.
            if (paymentMethod == "BankTransfer")
            {
                return BadRequest(new
                {
                    message =
                        "Chuyển khoản phải được xác minh qua PayOS. " +
                        "Vui lòng sử dụng API CreateInvoicePayment."
                });
            }

            if (paymentMethod != "Cash")
            {
                return BadRequest(new
                {
                    message =
                        "Phương thức thanh toán chỉ được là Cash hoặc BankTransfer."
                });
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var invoice = await _context.Invoices
                    .FirstOrDefaultAsync(i => i.Id == id);

                if (invoice == null)
                {
                    await transaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Không tìm thấy hóa đơn."
                    });
                }

                if (invoice.PaymentStatus != "Unpaid")
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message =
                            "Hóa đơn không ở trạng thái chưa thanh toán."
                    });
                }

                if (invoice.Subtotal <= 0)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Số tiền hóa đơn không hợp lệ."
                    });
                }

                var now = DateTime.UtcNow;

                var paymentTransaction = new PaymentTransaction
                {
                    InvoiceId = invoice.Id,
                    TransactionType = "Payment",
                    PaymentMethod = "Cash",
                    Amount = invoice.Subtotal,
                    Status = "Succeeded",
                    Notes = "Thanh toán tiền mặt tại nhà hàng.",
                    CreatedAt = now,
                    CompletedAt = now
                };

                invoice.PaymentStatus = "Paid";
                invoice.PaymentMethod = "Cash";
                invoice.PaidAt = now;

                _context.PaymentTransactions.Add(paymentTransaction);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Ghi nhận thanh toán tiền mặt thành công.",
                    invoiceId = invoice.Id,
                    transactionId = paymentTransaction.Id,
                    amount = paymentTransaction.Amount,
                    invoice.PaymentStatus,
                    invoice.PaymentMethod,
                    invoice.PaidAt
                });
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message =
                        "Không thể ghi nhận thanh toán. " +
                        "Vui lòng kiểm tra trạng thái hóa đơn."
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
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