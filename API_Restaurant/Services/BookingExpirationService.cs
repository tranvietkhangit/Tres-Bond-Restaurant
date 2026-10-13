
using API_Restaurant.Data;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace API_Restaurant.Services
{
    public class BookingExpirationService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<BookingExpirationService> _logger;

        public BookingExpirationService(
            IServiceScopeFactory scopeFactory,
            ILogger<BookingExpirationService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ExpirePaymentsAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Lỗi khi xử lý giao dịch thanh toán hết hạn.");
                }

                try
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(30),
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        private async Task ExpirePaymentsAsync(
            CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();

            var context = scope.ServiceProvider
                .GetRequiredService<RestaurantDbContext>();

            var now = DateTime.UtcNow;

            // Lấy các giao dịch chuyển khoản đang chờ và đã hết hạn.
            var expiredIds = await context.PaymentTransactions
                .AsNoTracking()
                .Where(t =>
                    t.TransactionType == "Payment" &&
                    t.PaymentMethod == "BankTransfer" &&
                    t.Status == "Pending" &&
                    t.ExpiresAt.HasValue &&
                    t.ExpiresAt.Value <= now)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);

            foreach (var paymentId in expiredIds)
            {
                await using var dbTransaction =
                    await context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                try
                {
                    var payment = await context.PaymentTransactions
                        .Include(t => t.Reservation)
                        .Include(t => t.Invoice)
                        .FirstOrDefaultAsync(
                            t => t.Id == paymentId,
                            cancellationToken);

                    // Webhook có thể đã cập nhật giao dịch.
                    if (payment == null ||
                        payment.Status != "Pending" ||
                        !payment.ExpiresAt.HasValue ||
                        payment.ExpiresAt.Value > DateTime.UtcNow)
                    {
                        await dbTransaction.RollbackAsync(
                            cancellationToken);
                        continue;
                    }

                    // Giao dịch đặt cọc.
                    if (payment.Reservation != null)
                    {
                        var reservation = payment.Reservation;

                        // Không hủy đặt bàn đã được xác nhận hoặc xử lý.
                        if (reservation.Status != "Pending")
                        {
                            await dbTransaction.RollbackAsync(
                                cancellationToken);
                            continue;
                        }

                        payment.Status = "Failed";
                        payment.Notes =
                            "Giao dịch đặt cọc hết hạn chờ thanh toán.";

                        reservation.Status = "Cancelled";

                        if (reservation.RestaurantTableId.HasValue)
                        {
                            var table = await context.RestaurantTables
                                .FirstOrDefaultAsync(
                                    t => t.Id ==
                                        reservation.RestaurantTableId.Value,
                                    cancellationToken);

                            if (table != null &&
                                table.Status == "Reserved")
                            {
                                var hasOtherActiveReservation =
                                    await context.Reservations.AnyAsync(r =>
                                        r.Id != reservation.Id &&
                                        r.RestaurantTableId == table.Id &&
                                        r.DinnerSlotId ==
                                            reservation.DinnerSlotId &&
                                        r.ReservationDateTime.Date ==
                                            reservation.ReservationDateTime.Date &&
                                        (r.Status == "Pending" ||
                                         r.Status == "Confirmed" ||
                                         r.Status == "CheckedIn"),
                                        cancellationToken);

                                var hasActiveSession =
                                    await context.DiningSessions.AnyAsync(s =>
                                        s.RestaurantTableId == table.Id &&
                                        s.Status == "Active",
                                        cancellationToken);

                                if (!hasOtherActiveReservation &&
                                    !hasActiveSession)
                                {
                                    table.Status = "Available";
                                }
                            }
                        }
                    }
                    // Giao dịch thanh toán hóa đơn.
                    else if (payment.Invoice != null)
                    {
                        if (payment.Invoice.PaymentStatus != "Unpaid")
                        {
                            await dbTransaction.RollbackAsync(
                                cancellationToken);
                            continue;
                        }

                        payment.Status = "Failed";
                        payment.Notes =
                            "Giao dịch thanh toán hóa đơn hết hạn chờ thanh toán.";
                    }
                    else
                    {
                        // Không tự động kết luận giao dịch không rõ đối tượng.
                        _logger.LogWarning(
                            "Giao dịch {PaymentId} không liên kết hóa đơn hoặc đặt bàn.",
                            payment.Id);

                        await dbTransaction.RollbackAsync(
                            cancellationToken);
                        continue;
                    }

                    await context.SaveChangesAsync(cancellationToken);
                    await dbTransaction.CommitAsync(cancellationToken);

                    _logger.LogInformation(
                        "Đã xử lý giao dịch {PaymentId} hết hạn.",
                        payment.Id);
                }
                catch
                {
                    await dbTransaction.RollbackAsync(
                        cancellationToken);
                    throw;
                }
            }
        }
    }
}
