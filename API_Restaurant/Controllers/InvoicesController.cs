using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class InvoicesController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public InvoicesController(RestaurantDbContext context)
        {
            _context = context;
        } 
        // GET: api/Invoices/GetInvoiceById/{id}
        [HttpGet("GetInvoiceById/{id}")]
        public async Task<IActionResult> GetInvoiceById(int id)
        {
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
                items = invoice.InvoiceDetails.Select(d => new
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

        // GET: api/Invoices/GetInvoiceByDiningSession/{diningSessionId}
        [HttpGet("GetInvoiceByDiningSession/{diningSessionId}")]
        public async Task<IActionResult> GetInvoiceByDiningSession(
            int diningSessionId)
        {
            var sessionExists = await _context.DiningSessions
                .AnyAsync(s => s.Id == diningSessionId);

            if (!sessionExists)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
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
                items = invoice.InvoiceDetails.Select(d => new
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
        public async Task<IActionResult> CreateInvoice(
            [FromBody] CreateInvoiceRequest request)
        {
            // 1. Kiểm tra phiên dùng bữa
            var session = await _context.DiningSessions
                .FirstOrDefaultAsync(s => s.Id == request.DiningSessionId);

            if (session == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            if (session.Status != "Completed")
            {
                return BadRequest(new
                {
                    message = "Chỉ được lập hóa đơn khi phiên dùng bữa đã kết thúc"
                });
            }

            // 2. Kiểm tra hóa đơn đã tồn tại chưa
            var existingInvoice = await _context.Invoices
                .AnyAsync(i => i.DiningSessionId == session.Id);

            if (existingInvoice)
            {
                return BadRequest(new
                {
                    message = "Phiên dùng bữa này đã có hóa đơn"
                });
            }

            // 3. Lấy tất cả đơn gọi món của phiên
            var orders = await _context.Orders
                .Include(o => o.OrderDetails)
                    .ThenInclude(d => d.Menu)
                .Where(o => o.DiningSessionId == session.Id)
                .ToListAsync();

            if (!orders.Any())
            {
                return BadRequest(new
                {
                    message = "Phiên dùng bữa chưa có đơn gọi món"
                });
            }

            // 4. Không lập hóa đơn khi còn đơn chưa xử lý xong
            var unfinishedOrder = orders.FirstOrDefault(
                o => o.Status == "Pending" ||
                     o.Status == "Preparing");

            if (unfinishedOrder != null)
            {
                return BadRequest(new
                {
                    message = "Vẫn còn đơn gọi món chưa được phục vụ hoặc hủy"
                });
            }

            // 5. Chỉ tính tiền những món thuộc đơn đã phục vụ
            var servedDetails = orders
                .Where(o => o.Status == "Served")
                .SelectMany(o => o.OrderDetails)
                .ToList();

            if (!servedDetails.Any())
            {
                return BadRequest(new
                {
                    message = "Không có món nào được phục vụ để lập hóa đơn"
                });
            }

            // 6. Tạo hóa đơn tổng hợp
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

            return CreatedAtAction(
                nameof(GetInvoiceById),
                new { id = invoice.Id },
                new
                {
                    message = "Lập hóa đơn thành công",
                    invoiceId = invoice.Id,
                    diningSessionId = invoice.DiningSessionId,
                    invoice.CreatedAt,
                    invoice.Subtotal,
                    invoice.PaymentStatus,
                    items = invoice.InvoiceDetails.Select(d => new
                    {
                        d.MenuName,
                        d.Quantity,
                        d.UnitPrice,
                        d.Subtotal
                    })
                });
        }
        // PUT: api/Invoices/PayInvoice/{id}
        [HttpPut("PayInvoice/{id}")]
        public async Task<IActionResult> PayInvoice(
            int id,
            [FromBody] PayInvoiceRequest request)
        {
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
                return BadRequest(new
                {
                    message = "Hóa đơn không ở trạng thái chưa thanh toán"
                });
            }

            if (request.PaymentMethod != "Cash" &&
                request.PaymentMethod != "BankTransfer")
            {
                return BadRequest(new
                {
                    message = "Phương thức thanh toán chỉ được là Cash hoặc BankTransfer"
                });
            }

            invoice.PaymentStatus = "Paid";
            invoice.PaymentMethod = request.PaymentMethod;
            invoice.PaidAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Thanh toán hóa đơn thành công",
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