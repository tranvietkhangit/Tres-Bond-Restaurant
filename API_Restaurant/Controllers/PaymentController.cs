using System.Net.Http.Headers;
using PayOS;
using API_Restaurant.Data;
using API_Restaurant.Models;
using API_Restaurant.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PayOS.Models.Webhooks;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PaymentsController : ControllerBase
    {
        private readonly RestaurantDbContext _context;
        private readonly BookingPaymentService _bookingPaymentService;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PaymentsController> _logger;
        private readonly InvoiceReceiptService _receipt;

        public PaymentsController(
            RestaurantDbContext context,
            BookingPaymentService bookingPaymentService,
            IConfiguration configuration,
            ILogger<PaymentsController> logger,
            InvoiceReceiptService receipt)
        {
            _context = context;
            _bookingPaymentService = bookingPaymentService;
            _configuration = configuration;
            _logger = logger;
            _receipt = receipt;
        }

        // GET: api/Payments/GetReservationDeposit/5
        // Trả trạng thái giao dịch đặt cọc mới nhất của một lượt đặt bàn.
        [HttpGet("GetReservationDeposit/{reservationId:int}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetReservationDeposit(
            int reservationId)
        {
            if (reservationId <= 0)
            {
                return BadRequest(new
                {
                    message = "ID lượt đặt bàn không hợp lệ."
                });
            }

            return await BuildDepositResponseAsync(
                _context.PaymentTransactions.Where(t =>
                    t.ReservationId == reservationId));
        }

        // GET: api/Payments/GetDepositByOrderCode/123456
        // Dùng cho trang kết quả sau khi PayOS chuyển khách về website.
        // orderCode chỉ là khóa tra cứu; trạng thái luôn lấy từ database.
        [HttpGet("GetDepositByOrderCode/{orderCode:long}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetDepositByOrderCode(
            long orderCode)
        {
            if (orderCode <= 0)
            {
                return BadRequest(new
                {
                    message = "Mã đơn hàng không hợp lệ."
                });
            }

            return await BuildDepositResponseAsync(
                _context.PaymentTransactions.Where(t =>
                    t.PayOSOrderCode == orderCode));
        }

        private async Task<IActionResult> BuildDepositResponseAsync(
            IQueryable<PaymentTransaction> source)
        {
            // Đồng bộ trạng thái trực tiếp từ PayOS khi webhook chưa tới localhost.
            var pendingOrder = await source.AsNoTracking()
                .Where(t => t.Status == "Pending" && t.PayOSOrderCode != null)
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => t.PayOSOrderCode).FirstOrDefaultAsync();
            if (pendingOrder.HasValue)
                await ReconcilePayOsAsync(pendingOrder.Value);

            var tx = await source
                .AsNoTracking()
                .Where(t =>
                    t.ReservationId != null &&
                    t.TransactionType == "Payment")
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new
                {
                    t.Id,
                    t.ReservationId,
                    t.Amount,
                    t.Status,
                    t.CheckoutUrl,
                    t.QrCode,
                    t.PayOSOrderCode,
                    t.ExpiresAt,
                    t.CompletedAt,
                    ReservationStatus = t.Reservation != null
                        ? t.Reservation.Status : null,
                    OwnerId = t.Reservation != null
                        ? t.Reservation.UserId : null
                })
                .FirstOrDefaultAsync();

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            // Khách chỉ xem giao dịch của mình; trả 404 để không lộ sự tồn tại.
            if (tx == null ||
                (User.IsInRole("Customer") && tx.OwnerId != userId))
            {
                return NotFound(new
                {
                    message = "Không tìm thấy giao dịch đặt cọc."
                });
            }

            var expiresUtc = tx.ExpiresAt.HasValue
                ? DateTime.SpecifyKind(tx.ExpiresAt.Value, DateTimeKind.Utc)
                : (DateTime?)null;

            var canPay =
                tx.Status == "Pending" &&
                tx.ReservationStatus == "Pending" &&
                expiresUtc.HasValue &&
                expiresUtc.Value > DateTime.UtcNow;

            return Ok(new
            {
                transactionId = tx.Id,
                reservationId = tx.ReservationId,
                amount = tx.Amount,
                status = tx.Status,
                reservationStatus = tx.ReservationStatus,
                expiresAtUtc = expiresUtc,
                completedAt = tx.CompletedAt,
                canPay,
                checkoutUrl = canPay ? tx.CheckoutUrl : null,
                qrCode = canPay ? tx.QrCode : null,
                orderCode = tx.PayOSOrderCode,
                remainingSeconds = canPay
                    ? (int)Math.Max(0,
                        (expiresUtc!.Value - DateTime.UtcNow).TotalSeconds)
                    : 0
            });
        }

        // Fallback server-to-server: chỉ tin API PayOS, không tin query string trả về.
        private async Task ReconcilePayOsAsync(long orderCode)
        {
            var clientId = _configuration["PayOS:ClientId"];
            var apiKey = _configuration["PayOS:ApiKey"];
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(apiKey))
                return;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
                using var request = new HttpRequestMessage(HttpMethod.Get,
                    $"https://api-merchant.payos.vn/v2/payment-requests/{orderCode}");
                request.Headers.Add("x-client-id", clientId);
                request.Headers.Add("x-api-key", apiKey);
                using var response = await http.SendAsync(request);
                if (!response.IsSuccessStatusCode) return;
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var root = json.RootElement;
                if (!root.TryGetProperty("code", out var code) || code.GetString() != "00" ||
                    !root.TryGetProperty("data", out var data) ||
                    !data.TryGetProperty("status", out var status) || status.GetString() != "PAID") return;
                if (!data.TryGetProperty("orderCode", out var order) || order.GetInt64() != orderCode ||
                    !data.TryGetProperty("amount", out var amount)) return;
                var paidAmount = amount.GetDecimal();

                await using var dbTx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var tx = await _context.PaymentTransactions.Include(t => t.Reservation)
                    .FirstOrDefaultAsync(t => t.PayOSOrderCode == orderCode);
                if (tx == null || tx.Status != "Pending" || tx.Amount != paidAmount ||
                    tx.TransactionType != "Payment" || tx.PaymentMethod != "BankTransfer")
                {
                    await dbTx.RollbackAsync();
                    return;
                }
                if (tx.Reservation != null)
                {
                    if (tx.Reservation.Status != "Pending" ||
                        (tx.ExpiresAt.HasValue && tx.ExpiresAt.Value <= DateTime.UtcNow))
                    {
                        tx.Notes = "PayOS đã nhận tiền nhưng đặt bàn hết hạn/đã hủy; cần đối soát.";
                    }
                    else
                    {
                        tx.Status = "Succeeded";
                        tx.CompletedAt = DateTime.UtcNow;
                        tx.Reservation.Status = "Confirmed";
                    }
                }
                else
                {
                    tx.Notes = "PayOS đã nhận tiền nhưng giao dịch thiếu đặt bàn; cần đối soát.";
                }
                await _context.SaveChangesAsync();
                await dbTx.CommitAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không đồng bộ được PayOS order {OrderCode}", orderCode);
            }
        }

        // Giải phóng bàn khi đặt bàn bị hủy mà không còn lượt đặt/phiên khác.
        private async Task ReleaseTableIfUnusedAsync(
            Reservation reservation)
        {
            if (!reservation.RestaurantTableId.HasValue)
                return;

            var table = await _context.RestaurantTables
                .FirstOrDefaultAsync(t =>
                    t.Id == reservation.RestaurantTableId.Value);

            if (table == null || table.Status != "Reserved")
                return;

            var hasOtherActiveReservation =
                await _context.Reservations.AnyAsync(r =>
                    r.Id != reservation.Id &&
                    r.RestaurantTableId == table.Id &&
                    r.DinnerSlotId == reservation.DinnerSlotId &&
                    r.ReservationDateTime.Date ==
                        reservation.ReservationDateTime.Date &&
                    (r.Status == "Pending" ||
                     r.Status == "Confirmed" ||
                     r.Status == "CheckedIn"));

            var hasActiveSession =
                await _context.DiningSessions.AnyAsync(s =>
                    s.RestaurantTableId == table.Id &&
                    s.Status == "Active");

            if (!hasOtherActiveReservation && !hasActiveSession)
                table.Status = "Available";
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
                    t.ReservationId,
                    t.TransactionType,
                    t.PaymentMethod,
                    t.Amount,
                    t.Status,
                    t.ReferenceCode,
                    t.PayOSOrderCode,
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
                    message = "ID giao dịch không hợp lệ."
                });
            }

            var transaction = await _context.PaymentTransactions
                .AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => new
                {
                    t.Id,
                    t.InvoiceId,
                    t.ReservationId,
                    t.TransactionType,
                    t.PaymentMethod,
                    t.Amount,
                    t.Status,
                    t.ReferenceCode,
                    t.PayOSOrderCode,
                    t.Notes,
                    t.CreatedAt,
                    t.CompletedAt
                })
                .FirstOrDefaultAsync();


            if (transaction == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy giao dịch."
                });
            }


            if (User.IsInRole("Customer"))
            {
                var ownsInvoice =
                    transaction.InvoiceId.HasValue &&
                    await IsInvoiceOwnerAsync(
                        transaction.InvoiceId.Value);

                var ownsReservation =
                    transaction.ReservationId.HasValue &&
                    await IsReservationOwnerAsync(
                        transaction.ReservationId.Value);

                if (!ownsInvoice && !ownsReservation)
                {
                    return Forbid();
                }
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
                    message = "ID hóa đơn không hợp lệ."
                });
            }

            var invoiceExists = await _context.Invoices
                .AnyAsync(i => i.Id == invoiceId);

            if (!invoiceExists)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy hóa đơn."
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
                    t.PayOSOrderCode,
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
        // Endpoint này chỉ xác nhận tiền mặt.
        [HttpPost("ConfirmPayment")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> ConfirmPayment(
            [FromBody] ConfirmPaymentRequest request)
        {
            if (request.PaymentMethod?.Trim() != "Cash")
            {
                return BadRequest(new
                {
                    message =
                        "Endpoint này chỉ dùng để xác nhận tiền mặt. " +
                        "Chuyển khoản phải được PayOS xác minh qua webhook."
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
                        message = "Không tìm thấy hóa đơn."
                    });
                }

                if (invoice.PaymentStatus != "Unpaid")
                {
                    await dbTransaction.RollbackAsync();

                    return Conflict(new
                    {
                        message =
                            "Hóa đơn không ở trạng thái chưa thanh toán."
                    });
                }

                if (invoice.Subtotal <= 0)
                {
                    await dbTransaction.RollbackAsync();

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
                    ReferenceCode = request.ReferenceCode?.Trim(),
                    Notes = request.Notes?.Trim(),
                    CreatedAt = now,
                    CompletedAt = now
                };

                invoice.PaymentStatus = "Paid";
                invoice.PaymentMethod = "Cash";
                invoice.PaidAt = now;

                _context.PaymentTransactions.Add(paymentTransaction);

                await _context.SaveChangesAsync();
                await dbTransaction.CommitAsync();

                return Ok(new
                {
                    message = "Xác nhận thanh toán tiền mặt thành công.",
                    transactionId = paymentTransaction.Id,
                    invoiceId = invoice.Id,
                    amount = paymentTransaction.Amount,
                    paymentMethod = paymentTransaction.PaymentMethod,
                    transactionStatus = paymentTransaction.Status,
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
                        "Không thể lưu giao dịch. Hãy kiểm tra trạng thái hóa đơn."
                });
            }
            catch
            {
                await dbTransaction.RollbackAsync();
                throw;
            }
        }

        // POST: api/Payments/CreateInvoicePayment
        [HttpPost("CreateInvoicePayment")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> CreateInvoicePayment(
            [FromBody] CreateInvoicePaymentRequest request)
        {
            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var invoice = await _context.Invoices
                .Include(i => i.DiningSession)
                .FirstOrDefaultAsync(i =>
                    i.Id == request.InvoiceId &&
                    i.DiningSession != null &&
                    i.DiningSession.UserId == userId);

            if (invoice == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy hóa đơn."
                });
            }

            if (invoice.PaymentStatus != "Unpaid")
            {
                return Conflict(new
                {
                    message =
                        "Hóa đơn không ở trạng thái chưa thanh toán."
                });
            }

            if (invoice.Subtotal <= 0 ||
                invoice.Subtotal != decimal.Truncate(invoice.Subtotal) ||
                invoice.Subtotal > int.MaxValue)
            {
                return BadRequest(new
                {
                    message =
                        "Số tiền hóa đơn không hợp lệ đối với PayOS."
                });
            }

            var pendingExists = await _context.PaymentTransactions
                .AnyAsync(t =>
                    t.InvoiceId == invoice.Id &&
                    t.TransactionType == "Payment" &&
                    t.PaymentMethod == "BankTransfer" &&
                    t.Status == "Pending");

            if (pendingExists)
            {
                return Conflict(new
                {
                    message =
                        "Hóa đơn đã có giao dịch chuyển khoản đang chờ."
                });
            }

            var returnUrl = _configuration["PayOS:ReturnUrl"];
            var cancelUrl = _configuration["PayOS:CancelUrl"];

            if (string.IsNullOrWhiteSpace(returnUrl) ||
                string.IsNullOrWhiteSpace(cancelUrl))
            {
                return StatusCode(500, new
                {
                    message =
                        "Chưa cấu hình PayOS ReturnUrl hoặc CancelUrl."
                });
            }

            // PayOS OrderCode là long trong SDK đang dùng.
            // Nếu model của bạn dùng int?, hãy đổi kiểu model/DB
            // tương ứng trước khi chạy.
            var orderCode =
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            var now = DateTime.UtcNow;

            var transaction = new PaymentTransaction
            {
                InvoiceId = invoice.Id,
                TransactionType = "Payment",
                PaymentMethod = "BankTransfer",
                Amount = invoice.Subtotal,
                Status = "Pending",
                PayOSOrderCode = orderCode,
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(10),
                Notes = "Thanh toán hóa đơn qua PayOS."
            };

            _context.PaymentTransactions.Add(transaction);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                _context.Entry(transaction).State = EntityState.Detached;

                return Conflict(new
                {
                    message =
                        "Hóa đơn đã có giao dịch chuyển khoản đang chờ. " +
                        "Vui lòng kiểm tra giao dịch hiện tại."
                });
            }

            try
            {
                var result = await _bookingPaymentService
                    .CreatePaymentLinkAsync(
                        orderCode,
                        decimal.ToInt32(invoice.Subtotal),
                        $"HD{invoice.Id}",
                        returnUrl,
                        cancelUrl);

                var json = JsonSerializer.Serialize(result);

                using var document =
                    JsonDocument.Parse(json);

                var root = document.RootElement;

                string? checkoutUrl = null;
                string? qrCode = null;

                if (root.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty property in root.EnumerateObject())
                    {
                        if (property.Name.Equals(
                            "checkoutUrl",
                            StringComparison.OrdinalIgnoreCase))
                        {
                            checkoutUrl = property.Value.ValueKind == JsonValueKind.String
                                ? property.Value.GetString()
                                : null;
                        }
                        else if (property.Name.Equals(
                            "qrCode",
                            StringComparison.OrdinalIgnoreCase))
                        {
                            qrCode = property.Value.ValueKind == JsonValueKind.String
                                ? property.Value.GetString()
                                : null;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(checkoutUrl))
                {
                    throw new InvalidOperationException(
                        "PayOS không trả về đường dẫn thanh toán.");
                }

                qrCode = qrCode?.Trim();

                if (string.IsNullOrWhiteSpace(qrCode))
                {
                    throw new InvalidOperationException(
                        "PayOS không trả về dữ liệu QR thanh toán.");
                }

                if (!qrCode.StartsWith("000201", StringComparison.Ordinal))
                {
                    _logger.LogWarning(
                        "QR PayOS không có tiền tố EMV. InvoiceId={InvoiceId}, OrderCode={OrderCode}, Length={Length}",
                        invoice.Id,
                        orderCode,
                        qrCode.Length);

                    throw new InvalidOperationException(
                        "Dữ liệu QR PayOS không đúng định dạng VietQR dự kiến.");
                }

                transaction.CheckoutUrl = checkoutUrl;
                transaction.QrCode = qrCode;

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "Đã tạo yêu cầu thanh toán.",
                    invoiceId = invoice.Id,
                    transactionId = transaction.Id,
                    orderCode,
                    amount = transaction.Amount,
                    transactionStatus = transaction.Status,
                    transaction.ExpiresAt,
                    transaction.CheckoutUrl,
                    transaction.QrCode
                });
            }
            catch
            {
                transaction.Status = "Failed";
                transaction.Notes =
                    "Không thể tạo liên kết PayOS. Cần kiểm tra nếu PayOS đã tạo link.";

                await _context.SaveChangesAsync();

                return StatusCode(502, new
                {
                    message =
                        "Không thể tạo liên kết thanh toán. " +
                        "Hãy kiểm tra trạng thái PayOS trước khi thử lại."
                });
            }
        }


        // Reception checkout: create the invoice and PayOS link for the BALANCE, not the subtotal.
        [HttpPost("StartReceptionCheckout/{diningSessionId:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> StartReceptionCheckout(int diningSessionId)
        {
            await using var dbtx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var session = await _context.DiningSessions.FirstOrDefaultAsync(s => s.Id == diningSessionId);
            if (session == null) return NotFound(new { message = "Không tìm thấy phiên dùng bữa." });
            if (session.Status != "Active") return Conflict(new { message = "Phiên không còn hoạt động." });
            if (await _context.Invoices.AnyAsync(i => i.DiningSessionId == diningSessionId))
                return Conflict(new { message = "Đã có hóa đơn; vui lòng đối soát, không tạo thêm QR." });
            var orders = await _context.Orders.Include(o => o.OrderDetails).ThenInclude(d => d.Menu)
                .Where(o => o.DiningSessionId == diningSessionId).ToListAsync();
            if (orders.Any(o => o.Status == "Pending" || o.Status == "Preparing"))
                return Conflict(new { message = "Còn món chưa phục vụ." });
            var details = orders.Where(o => o.Status == "Served").SelectMany(o => o.OrderDetails).ToList();
            if (details.Count == 0) return BadRequest(new { message = "Chưa có món đã phục vụ." });
            var subtotal = details.Sum(d => d.Quantity * d.UnitPrice);
            var deposit = session.ReservationId.HasValue
                ? await _context.PaymentTransactions.Where(t => t.ReservationId == session.ReservationId &&
                    t.TransactionType == "Payment" && t.Status == "Succeeded")
                    .SumAsync(t => (decimal?)t.Amount) ?? 0m : 0m;
            var due = subtotal - deposit;
            if (due <= 0 || due != decimal.Truncate(due) || due > int.MaxValue)
                return Conflict(new { message = "Số dư không hợp lệ hoặc cọc đã đủ; cần đối soát." });
            var returnUrl = _configuration["PayOS:ReturnUrl"];
            var cancelUrl = _configuration["PayOS:CancelUrl"];
            if (string.IsNullOrWhiteSpace(returnUrl) || string.IsNullOrWhiteSpace(cancelUrl))
                return StatusCode(500, new { message = "Thiếu PayOS:ReturnUrl hoặc PayOS:CancelUrl." });
            var now = DateTime.UtcNow;
            var invoice = new Invoice
            {
                DiningSessionId = diningSessionId,
                CreatedAt = now,
                Subtotal = subtotal,
                PaymentStatus = "Unpaid",
                PaymentMethod = "BankTransfer",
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
            var orderCode = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var payment = new PaymentTransaction
            {
                InvoiceId = invoice.Id,
                TransactionType = "Payment",
                PaymentMethod = "BankTransfer",
                Amount = due,
                Status = "Pending",
                PayOSOrderCode = orderCode,
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(10),
                Notes = "Thanh toán cuối bữa, đã khấu trừ cọc."
            };
            _context.PaymentTransactions.Add(payment);
            await _context.SaveChangesAsync();
            await dbtx.CommitAsync();
            try
            {
                var link = await _bookingPaymentService.CreatePaymentLinkAsync(orderCode,
                    decimal.ToInt32(due), $"HD{invoice.Id}", returnUrl, cancelUrl);
                using var doc = JsonDocument.Parse(JsonSerializer.Serialize(link));
                string? checkoutUrl = null, qrCode = null;
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Name.Equals("checkoutUrl", StringComparison.OrdinalIgnoreCase)) checkoutUrl = prop.Value.GetString();
                    if (prop.Name.Equals("qrCode", StringComparison.OrdinalIgnoreCase)) qrCode = prop.Value.GetString();
                }
                if (string.IsNullOrWhiteSpace(checkoutUrl)) throw new InvalidOperationException("PayOS không trả checkoutUrl.");
                payment.CheckoutUrl = checkoutUrl;
                payment.QrCode = qrCode;
                await _context.SaveChangesAsync();
                return Ok(new
                {
                    invoiceId = invoice.Id,
                    transactionId = payment.Id,
                    amount = due,
                    depositApplied = deposit,
                    subtotal,
                    checkoutUrl,
                    qrCode,
                    orderCode
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PayOS invoice link error {InvoiceId}", invoice.Id);
                // Keep pending for reconciliation: PayOS may have created the link already.
                payment.Notes = "Không rõ trạng thái tạo link; cần đối soát trước khi thu lại.";
                await _context.SaveChangesAsync();
                return StatusCode(502, new { message = "Không thể mở QR; kiểm tra PayOS trước khi thử lại." });
            }
        }

        // Đối soát trạng thái thật trên PayOS, kể cả giao dịch nội bộ đã Failed.
        // Không tự coi giao dịch hết hạn là đã thanh toán.
        private async Task<bool> ReconcileInvoicePayOsAsync(long orderCode)
        {
            var clientId = _configuration["PayOS:ClientId"];
            var apiKey = _configuration["PayOS:ApiKey"];
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(apiKey))
                return false;

            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
                using var request = new HttpRequestMessage(HttpMethod.Get,
                    $"https://api-merchant.payos.vn/v2/payment-requests/{orderCode}");
                request.Headers.Add("x-client-id", clientId);
                request.Headers.Add("x-api-key", apiKey);
                using var response = await http.SendAsync(request);
                if (!response.IsSuccessStatusCode) return false;
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var root = json.RootElement;
                if (!root.TryGetProperty("code", out var code) || code.GetString() != "00" ||
                    !root.TryGetProperty("data", out var data) ||
                    !data.TryGetProperty("status", out var status) || status.GetString() != "PAID" ||
                    !data.TryGetProperty("orderCode", out var order) || order.GetInt64() != orderCode ||
                    !data.TryGetProperty("amount", out var amount)) return false;

                var expectedAmount = amount.GetDecimal();
                if (data.TryGetProperty("amountPaid", out var amountPaid) &&
                    amountPaid.ValueKind == JsonValueKind.Number &&
                    amountPaid.GetDecimal() < expectedAmount) return false;

                await using var dbtx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var tx = await _context.PaymentTransactions.Include(t => t.Invoice)
                    .FirstOrDefaultAsync(t => t.PayOSOrderCode == orderCode);
                if (tx == null || tx.Invoice == null || tx.InvoiceId == null ||
                    tx.TransactionType != "Payment" || tx.PaymentMethod != "BankTransfer" ||
                    tx.Amount != expectedAmount)
                {
                    await dbtx.RollbackAsync();
                    return false;
                }

                if (tx.Status == "Succeeded" && tx.Invoice.PaymentStatus == "Paid")
                {
                    await dbtx.CommitAsync();
                    return true;
                }
                if (tx.Invoice.PaymentStatus != "Unpaid")
                {
                    tx.Notes = "PayOS xác nhận đã nhận tiền, nhưng hóa đơn không còn Unpaid; cần đối soát.";
                    await _context.SaveChangesAsync();
                    await dbtx.CommitAsync();
                    return false;
                }

                await CompleteInvoicePaymentAsync(tx);
                tx.Notes = "Đã đối soát thành công trực tiếp với PayOS.";
                await _context.SaveChangesAsync();
                await dbtx.CommitAsync();
                try { await _receipt.SendPaidReceiptAsync(tx.Invoice.Id); }
                catch (Exception ex) { _logger.LogWarning(ex, "Không gửi được biên nhận hóa đơn {InvoiceId}", tx.Invoice.Id); }
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể đối soát hóa đơn PayOS {OrderCode}", orderCode);
                return false;
            }
        }

        // Dùng chung cho webhook và đối soát: kết thúc phiên, cập nhật bàn một lần.
        private async Task CompleteInvoicePaymentAsync(PaymentTransaction tx, string? reference = null)
        {
            var invoice = tx.Invoice ?? throw new InvalidOperationException("Thiếu hóa đơn.");
            var now = DateTime.UtcNow;
            tx.Status = "Succeeded";
            if (!string.IsNullOrWhiteSpace(reference)) tx.ReferenceCode = reference;
            tx.CompletedAt ??= now;
            invoice.PaymentStatus = "Paid";
            invoice.PaymentMethod = "BankTransfer";
            invoice.PaidAt ??= now;
            var session = await _context.DiningSessions
                .FirstOrDefaultAsync(s => s.Id == invoice.DiningSessionId);
            if (session != null && session.Status == "Active")
            {
                session.Status = "Completed";
                session.EndedAt = now;
                if (session.ReservationId.HasValue)
                {
                    var reservation = await _context.Reservations
                        .FirstOrDefaultAsync(r => r.Id == session.ReservationId.Value);
                    if (reservation != null) reservation.Status = "Completed";
                }
                var table = await _context.RestaurantTables
                    .FirstOrDefaultAsync(t => t.Id == session.RestaurantTableId);
                if (table != null)
                {
                    var other = await _context.DiningSessions.AnyAsync(s =>
                        s.Id != session.Id && s.RestaurantTableId == table.Id && s.Status == "Active");
                    var upcoming = await _context.Reservations.AnyAsync(r =>
                        r.RestaurantTableId == table.Id && r.ReservationDateTime > DateTime.Now &&
                        (r.Status == "Pending" || r.Status == "Confirmed"));
                    table.Status = other ? "Occupied" : upcoming ? "Reserved" : "Available";
                }
            }
        }

        [HttpGet("ReceptionCheckoutStatus/{diningSessionId:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> ReceptionCheckoutStatus(int diningSessionId)
        {
            var invoice = await _context.Invoices.AsNoTracking()
                .Where(i => i.DiningSessionId == diningSessionId)
                .Select(i => new { i.Id, i.PaymentStatus, i.PaymentMethod, i.Subtotal }).FirstOrDefaultAsync();
            if (invoice == null) return NotFound(new { message = "Chưa có hóa đơn." });
            // Đối soát cả Failed: dịch vụ hết hạn có thể chạy trước webhook PayOS.
            var orders = await _context.PaymentTransactions.AsNoTracking()
                .Where(t => t.InvoiceId == invoice.Id && t.TransactionType == "Payment" &&
                    t.PaymentMethod == "BankTransfer" && t.PayOSOrderCode != null &&
                    (t.Status == "Pending" || t.Status == "Failed"))
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => t.PayOSOrderCode!.Value)
                .Take(5).ToListAsync();
            foreach (var orderCode in orders)
            {
                if (await ReconcileInvoicePayOsAsync(orderCode)) break;
            }
            invoice = await _context.Invoices.AsNoTracking()
                .Where(i => i.Id == invoice.Id)
                .Select(i => new { i.Id, i.PaymentStatus, i.PaymentMethod, i.Subtotal })
                .FirstAsync();
            var tx = await _context.PaymentTransactions.AsNoTracking()
                .Where(t => t.InvoiceId == invoice.Id && t.TransactionType == "Payment")
                .OrderByDescending(t => t.CreatedAt)
                .Select(t => new { t.Status, t.Amount, t.CheckoutUrl, t.QrCode, t.PayOSOrderCode })
                .FirstOrDefaultAsync();
            return Ok(new
            {
                invoice.Id,
                invoice.PaymentStatus,
                invoice.PaymentMethod,
                invoice.Subtotal,
                transaction = tx
            });
        }

        // POST: api/Payments/BookingWebhook
        // Dùng chung cho đặt cọc và thanh toán hóa đơn.
        [HttpPost("BookingWebhook")]
        [AllowAnonymous]
        public async Task<IActionResult> BookingWebhook(
            [FromBody] Webhook webhook)
        {
            if (webhook == null)
            {
                return BadRequest(new
                {
                    message = "Webhook không hợp lệ."
                });
            }

            try
            {
                var data = await _bookingPaymentService
                    .VerifyWebhookAsync(webhook);

                if (data == null)
                {
                    return BadRequest(new
                    {
                        message = "Không xác thực được webhook."
                    });
                }

                await using var dbTransaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable);

                var transaction = await _context.PaymentTransactions
                    .Include(t => t.Reservation)
                    .Include(t => t.Invoice)
                    .FirstOrDefaultAsync(t =>
                        t.PayOSOrderCode == data.OrderCode);

                if (transaction == null)
                {
                    await dbTransaction.RollbackAsync();

                    return Ok(new
                    {
                        message =
                            "Webhook hợp lệ nhưng không có giao dịch nội bộ tương ứng."
                    });
                }

                if (transaction.TransactionType != "Payment" ||
                    transaction.PaymentMethod != "BankTransfer")
                {
                    await dbTransaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Loại giao dịch PayOS không hợp lệ."
                    });
                }

                if (transaction.Status == "Succeeded")
                {
                    await dbTransaction.CommitAsync();

                    return Ok(new
                    {
                        message = "Giao dịch đã được xử lý trước đó.",
                        transactionId = transaction.Id,
                        transactionStatus = transaction.Status
                    });
                }

                if (data.Amount != transaction.Amount)
                {
                    await dbTransaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Số tiền thanh toán không khớp."
                    });
                }

                if (data.Code != "00")
                {
                    transaction.Status = "Failed";
                    transaction.Notes =
                        $"PayOS báo giao dịch không thành công: {data.Code}";

                    // SRS 3.4 bước 6: thanh toán thất bại phải giải phóng
                    // đặt bàn. BookingExpirationService chỉ xử lý giao dịch
                    // còn Pending nên không dọn được trường hợp này.
                    if (transaction.Reservation != null &&
                        transaction.Reservation.Status == "Pending")
                    {
                        transaction.Reservation.Status = "Cancelled";
                        await ReleaseTableIfUnusedAsync(
                            transaction.Reservation);
                    }

                    await _context.SaveChangesAsync();
                    await dbTransaction.CommitAsync();

                    return Ok(new
                    {
                        message = "PayOS chưa xác nhận thanh toán thành công.",
                        transactionId = transaction.Id,
                        transactionStatus = transaction.Status
                    });
                }

                // Xử lý giao dịch đặt cọc.
                if (transaction.ReservationId.HasValue &&
                    transaction.Reservation != null)
                {
                    var reservation = transaction.Reservation;

                    if (reservation.Status != "Pending" ||
                        (transaction.ExpiresAt.HasValue &&
                         transaction.ExpiresAt.Value <= DateTime.UtcNow))
                    {
                        transaction.Notes =
                            "PayOS báo đã nhận tiền nhưng đặt bàn đã hết hạn hoặc không còn Pending. Cần đối soát.";

                        // Không ghi Failed cho giao dịch mà PayOS đã báo thành công.
                        // Giữ Pending để nhân viên xử lý đối soát.
                        await _context.SaveChangesAsync();
                        await dbTransaction.CommitAsync();

                        return Ok(new
                        {
                            message =
                                "Giao dịch cần được đối soát trước khi xác nhận đặt bàn.",
                            transactionId = transaction.Id,
                            reservationId = reservation.Id,
                            reservationStatus = reservation.Status
                        });
                    }

                    transaction.Status = "Succeeded";
                    transaction.ReferenceCode = data.Reference;
                    transaction.CompletedAt = DateTime.UtcNow;

                    reservation.Status = "Confirmed";

                    await _context.SaveChangesAsync();
                    await dbTransaction.CommitAsync();

                    return Ok(new
                    {
                        message = "Thanh toán đặt cọc thành công.",
                        transactionId = transaction.Id,
                        reservationId = reservation.Id,
                        transactionStatus = transaction.Status,
                        reservationStatus = reservation.Status
                    });
                }

                // Xử lý giao dịch thanh toán hóa đơn.
                if (transaction.InvoiceId.HasValue &&
                    transaction.Invoice != null)
                {
                    var invoice = transaction.Invoice;

                    if (invoice.PaymentStatus != "Unpaid")
                    {
                        transaction.Notes =
                            "PayOS báo đã nhận tiền nhưng hóa đơn đã được thanh toán hoặc giao dịch đến muộn. Cần đối soát.";

                        await _context.SaveChangesAsync();
                        await dbTransaction.CommitAsync();

                        return Ok(new
                        {
                            message =
                                "Giao dịch cần được đối soát. Hóa đơn chưa được tự động cập nhật.",
                            transactionId = transaction.Id,
                            invoiceId = invoice.Id,
                            invoicePaymentStatus = invoice.PaymentStatus
                        });
                    }

                    await CompleteInvoicePaymentAsync(transaction, data.Reference);

                    await _context.SaveChangesAsync();
                    await dbTransaction.CommitAsync();
                    // Email chỉ gửi sau commit. Thất bại không làm đảo ngược thanh toán.
                    var receiptSent = await _receipt.SendPaidReceiptAsync(invoice.Id);

                    return Ok(new
                    {
                        receiptSent,
                        message = "Thanh toán hóa đơn thành công.",
                        transactionId = transaction.Id,
                        invoiceId = invoice.Id,
                        transactionStatus = transaction.Status,
                        invoicePaymentStatus = invoice.PaymentStatus,
                        invoicePaidAt = invoice.PaidAt
                    });
                }

                await dbTransaction.RollbackAsync();

                return BadRequest(new
                {
                    message =
                        "Giao dịch không liên kết với đặt bàn hoặc hóa đơn."
                });
            }
            catch (Exception ex)
            {
                // Trả 500 để PayOS gửi lại webhook; không nuốt lỗi âm thầm.
                _logger.LogError(
                    ex,
                    "Lỗi xử lý webhook PayOS.");

                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        message = "Lỗi xử lý webhook."
                    });
            }
        }
        // POST: api/Payments/ConfirmWebhook
        [HttpPost("ConfirmWebhook")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ConfirmWebhook()
        {
            var environment = HttpContext.RequestServices
                .GetRequiredService<IWebHostEnvironment>();

            if (!environment.IsDevelopment())
            {
                return NotFound();
            }

            var webhookUrl = _configuration["PayOS:WebhookUrl"];

            if (string.IsNullOrWhiteSpace(webhookUrl))
            {
                return BadRequest(new
                {
                    message =
                        "Chưa cấu hình PayOS:WebhookUrl " +
                        "(User Secrets), ví dụ " +
                        "https://<tunnel>/api/Payments/BookingWebhook."
                });
            }

            try
            {
                var payOSClient = HttpContext.RequestServices
                    .GetRequiredService<PayOSClient>();

                var result = await payOSClient.Webhooks
                    .ConfirmAsync(webhookUrl);

                return Ok(new
                {
                    message = "PayOS đã xác nhận webhook.",
                    result
                });
            }
            catch (Exception ex)
            {
                return StatusCode(502, new
                {
                    message = "Không thể xác nhận webhook PayOS.",
                    error = ex.Message
                });
            }
        }
        private async Task<bool> IsInvoiceOwnerAsync(int invoiceId)
        {
            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return false;

            return await _context.Invoices
                .AnyAsync(i =>
                    i.Id == invoiceId &&
                    i.DiningSession != null &&
                    i.DiningSession.UserId == userId);
        }

        private async Task<bool> IsReservationOwnerAsync(
            int reservationId)
        {
            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return false;

            return await _context.Reservations
                .AnyAsync(r =>
                    r.Id == reservationId &&
                    r.UserId == userId);
        }
    }

    public class CreateInvoicePaymentRequest
    {
        [Range(1, int.MaxValue)]
        public int InvoiceId { get; set; }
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
