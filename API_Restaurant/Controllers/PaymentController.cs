using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PaymentsController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public PaymentsController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/Payments/GetAllTransactions
        [HttpGet("GetAllTransactions")]
        public async Task<IActionResult> GetAllTransactions()
        {
            var transactions = await _context.PaymentTransactions
                .AsNoTracking()
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new
                {
                    t.Id,
                    t.InvoiceId,
                    t.TransactionType,
                    t.PaymentMethod,
                    t.Amount,
                    t.Status,
                    t.ReferenceCode,
                    t.Notes,
                    t.CreatedAt,
                    t.CompletedAt
                })
                .ToListAsync();

            return Ok(transactions);
        }

        // GET: api/Payments/GetTransactionById/{id}
        [HttpGet("GetTransactionById/{id}")]
        public async Task<IActionResult> GetTransactionById(int id)
        {
            var transaction = await _context.PaymentTransactions
                .AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => new
                {
                    t.Id,
                    t.InvoiceId,
                    t.TransactionType,
                    t.PaymentMethod,
                    t.Amount,
                    t.Status,
                    t.ReferenceCode,
                    t.Notes,
                    t.CreatedAt,
                    t.CompletedAt
                })
                .FirstOrDefaultAsync();

            if (transaction == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy giao dịch"
                });
            }

            return Ok(transaction);
        }

        // GET: api/Payments/GetTransactionsByInvoice/{invoiceId}
        [HttpGet("GetTransactionsByInvoice/{invoiceId}")]
        public async Task<IActionResult> GetTransactionsByInvoice(int invoiceId)
        {
            var invoiceExists = await _context.Invoices
                .AnyAsync(i => i.Id == invoiceId);

            if (!invoiceExists)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy hóa đơn"
                });
            }

            var transactions = await _context.PaymentTransactions
                .AsNoTracking()
                .Where(t => t.InvoiceId == invoiceId)
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new
                {
                    t.Id,
                    t.InvoiceId,
                    t.TransactionType,
                    t.PaymentMethod,
                    t.Amount,
                    t.Status,
                    t.ReferenceCode,
                    t.Notes,
                    t.CreatedAt,
                    t.CompletedAt
                })
                .ToListAsync();

            return Ok(new
            {
                invoiceId,
                transactionCount = transactions.Count,
                transactions
            });
        }
        // POST: api/Payments/ConfirmPayment
        [HttpPost("ConfirmPayment")]
        public async Task<IActionResult> ConfirmPayment(
            [FromBody] ConfirmPaymentRequest request)
        {
            await using var dbTransaction =
                await _context.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.Serializable);

            var invoice = await _context.Invoices
                .FirstOrDefaultAsync(i => i.Id == request.InvoiceId);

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

            if (invoice.Subtotal <= 0)
            {
                return BadRequest(new
                {
                    message = "Số tiền hóa đơn không hợp lệ"
                });
            }

            var now = DateTime.UtcNow;

            var transaction = new PaymentTransaction
            {
                InvoiceId = invoice.Id,
                TransactionType = "Payment",
                PaymentMethod = request.PaymentMethod,
                Amount = invoice.Subtotal,
                Status = "Succeeded",
                ReferenceCode = request.ReferenceCode?.Trim(),
                Notes = request.Notes?.Trim(),
                CreatedAt = now,
                CompletedAt = now
            };

            invoice.PaymentStatus = "Paid";
            invoice.PaymentMethod = request.PaymentMethod;
            invoice.PaidAt = now;

            _context.PaymentTransactions.Add(transaction);

            await _context.SaveChangesAsync();
            await dbTransaction.CommitAsync();

            return Ok(new
            {
                message = "Xác nhận thanh toán thành công",
                transactionId = transaction.Id,
                invoiceId = invoice.Id,
                transaction.Amount,
                transaction.TransactionType,
                transaction.PaymentMethod,
                transaction.Status,
                transaction.ReferenceCode,
                transaction.CreatedAt,
                transaction.CompletedAt,
                invoicePaymentStatus = invoice.PaymentStatus,
                invoicePaidAt = invoice.PaidAt
            });
        }
    }
    public class ConfirmPaymentRequest
    {
        [Range(1, int.MaxValue)]
        public int InvoiceId { get; set; }

        [Required]
        [RegularExpression("^(Cash|BankTransfer)$",
            ErrorMessage = "Phương thức chỉ được là Cash hoặc BankTransfer")]
        public string PaymentMethod { get; set; } = string.Empty;

        [StringLength(100)]
        public string? ReferenceCode { get; set; }

        [StringLength(500)]
        public string? Notes { get; set; }
    }
}