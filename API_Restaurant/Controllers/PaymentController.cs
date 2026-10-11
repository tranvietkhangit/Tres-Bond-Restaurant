using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PaymentsController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public PaymentsController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/Payments/GetAllTransactions
        [HttpGet("GetAllTransactions")]
        [Authorize(Roles = "Admin,Receptionist")]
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

        // GET: api/Payments/GetTransactionById/1
        [HttpGet("GetTransactionById/{id:int}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetTransactionById(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID giao dịch không hợp lệ"
                });
            }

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

            if (User.IsInRole("Customer") &&
                !await IsInvoiceOwnerAsync(transaction.InvoiceId))
            {
                return Forbid();
            }

            return Ok(transaction);
        }

        // GET: api/Payments/GetTransactionsByInvoice/1
        [HttpGet("GetTransactionsByInvoice/{invoiceId:int}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetTransactionsByInvoice(
            int invoiceId)
        {
            if (invoiceId <= 0)
            {
                return BadRequest(new
                {
                    message = "ID hóa đơn không hợp lệ"
                });
            }

            var invoiceExists = await _context.Invoices
                .AnyAsync(i => i.Id == invoiceId);

            if (!invoiceExists)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy hóa đơn"
                });
            }

            if (User.IsInRole("Customer") &&
                !await IsInvoiceOwnerAsync(invoiceId))
            {
                return Forbid();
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
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> ConfirmPayment(
            [FromBody] ConfirmPaymentRequest request)
        {
            if (request.InvoiceId <= 0)
            {
                return BadRequest(new
                {
                    message = "ID hóa đơn không hợp lệ"
                });
            }

            var paymentMethod = request.PaymentMethod?.Trim();

            if (paymentMethod != "Cash" &&
                paymentMethod != "BankTransfer")
            {
                return BadRequest(new
                {
                    message =
                        "Phương thức thanh toán chỉ được là Cash hoặc BankTransfer"
                });
            }

            await using var dbTransaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var invoice = await _context.Invoices
                    .FirstOrDefaultAsync(
                        i => i.Id == request.InvoiceId);

                if (invoice == null)
                {
                    await dbTransaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Không tìm thấy hóa đơn"
                    });
                }

                if (invoice.PaymentStatus != "Unpaid")
                {
                    await dbTransaction.RollbackAsync();

                    return Conflict(new
                    {
                        message =
                            "Hóa đơn không ở trạng thái chưa thanh toán"
                    });
                }

                if (invoice.Subtotal <= 0)
                {
                    await dbTransaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Số tiền hóa đơn không hợp lệ"
                    });
                }

                var now = DateTime.UtcNow;

                var paymentTransaction = new PaymentTransaction
                {
                    InvoiceId = invoice.Id,
                    TransactionType = "Payment",
                    PaymentMethod = paymentMethod,
                    Amount = invoice.Subtotal,
                    Status = "Succeeded",
                    ReferenceCode = request.ReferenceCode?.Trim(),
                    Notes = request.Notes?.Trim(),
                    CreatedAt = now,
                    CompletedAt = now
                };

                invoice.PaymentStatus = "Paid";
                invoice.PaymentMethod = paymentMethod;
                invoice.PaidAt = now;

                _context.PaymentTransactions.Add(paymentTransaction);

                await _context.SaveChangesAsync();
                await dbTransaction.CommitAsync();

                return Ok(new
                {
                    message = "Xác nhận thanh toán thành công",
                    transactionId = paymentTransaction.Id,
                    invoiceId = invoice.Id,
                    paymentTransaction.Amount,
                    paymentTransaction.TransactionType,
                    paymentTransaction.PaymentMethod,
                    paymentTransaction.Status,
                    paymentTransaction.ReferenceCode,
                    paymentTransaction.CreatedAt,
                    paymentTransaction.CompletedAt,
                    invoicePaymentStatus = invoice.PaymentStatus,
                    invoicePaidAt = invoice.PaidAt
                });
            }
            catch (DbUpdateException)
            {
                await dbTransaction.RollbackAsync();

                return Conflict(new
                {
                    message =
                        "Không thể lưu giao dịch. Vui lòng kiểm tra trạng thái hóa đơn và thử lại."
                });
            }
            catch
            {
                await dbTransaction.RollbackAsync();
                throw;
            }
        }

        // Kiểm tra hóa đơn có thuộc khách hàng đang đăng nhập không.
        private async Task<bool> IsInvoiceOwnerAsync(int invoiceId)
        {
            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
            {
                return false;
            }

            return await _context.Invoices
                .AnyAsync(i =>
                    i.Id == invoiceId &&
                    i.DiningSession != null &&
                    i.DiningSession.UserId == userId);
        }
    }

    public class ConfirmPaymentRequest
    {
        [Range(1, int.MaxValue)]
        public int InvoiceId { get; set; }

        [Required]
        [RegularExpression(
            "^(Cash|BankTransfer)$",
            ErrorMessage =
                "Phương thức chỉ được là Cash hoặc BankTransfer")]
        public string PaymentMethod { get; set; } = string.Empty;

        [StringLength(100)]
        public string? ReferenceCode { get; set; }

        [StringLength(500)]
        public string? Notes { get; set; }
    }
}