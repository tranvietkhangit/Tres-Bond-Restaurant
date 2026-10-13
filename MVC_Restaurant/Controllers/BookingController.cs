using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models.Booking;
using MVC_Restaurant.Services;

namespace MVC_Restaurant.Controllers
{
    public class BookingController : ApiControllerBase
    {
        private readonly IHttpClientFactory _httpClientFactory;

        private static readonly HashSet<string> FloorPlanTableNames =
            Enumerable.Range(1, 15)
                .Select(i => $"T{i:00}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Khung giờ hiển thị (khớp với danh sách ở trang chọn bàn;
        // API vẫn là nơi kiểm tra khung giờ có tồn tại/hoạt động hay không).
        private static readonly Dictionary<int, string> SlotNames = new()
        {
            [1] = "Early Dinner · 17:30–19:00",
            [2] = "Main Dinner · 19:00–20:30",
            [3] = "Late Dinner · 20:30–22:00"
        };

        public BookingController(
            IHttpClientFactory httpClientFactory,
            RestaurantApiService api) : base(api)
        {
            _httpClientFactory = httpClientFactory;
        }

        // =====================================================
        // SƠ ĐỒ BÀN (công khai) - giữ nguyên hành vi hiện có
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Index(
            CancellationToken cancellationToken)
        {
            var client = _httpClientFactory
                .CreateClient("RestaurantAPI");

            try
            {
                var tables = await client.GetFromJsonAsync<
                    List<FloorPlanTableViewModel>>(
                    "api/RestaurantTables/GetFloorPlan",
                    cancellationToken);

                var floorPlan = (tables ??
                    new List<FloorPlanTableViewModel>())
                    .Where(t =>
                        FloorPlanTableNames.Contains(
                            t.TableName ?? string.Empty))
                    .OrderBy(t => t.TableName)
                    .ToList();

                return View(floorPlan);
            }
            catch (HttpRequestException)
            {
                ViewBag.ApiError =
                    "Không thể tải sơ đồ bàn. " +
                    "Vui lòng kiểm tra API nhà hàng.";

                return View(
                    new List<FloorPlanTableViewModel>());
            }
            catch (TaskCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                ViewBag.ApiError =
                    "API phản hồi quá lâu. " +
                    "Vui lòng thử lại sau.";

                return View(
                    new List<FloorPlanTableViewModel>());
            }
            catch (JsonException)
            {
                ViewBag.ApiError =
                    "Dữ liệu sơ đồ bàn từ API không hợp lệ.";

                return View(
                    new List<FloorPlanTableViewModel>());
            }
        }

        // =====================================================
        // TRA CỨU BÀN ĐÃ CÓ NGƯỜI ĐẶT (công khai, chỉ chuyển tiếp)
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Availability(
            string? date,
            int slotId,
            CancellationToken cancellationToken)
        {
            if (!DateOnly.TryParseExact(
                    date, "yyyy-MM-dd", out var parsedDate) ||
                slotId <= 0)
            {
                return BadRequest(new
                {
                    message = "Ngày hoặc khung giờ không hợp lệ."
                });
            }

            var result = await CallApiAsync(
                HttpMethod.Get,
                "api/Reservations/TableAvailability" +
                $"?date={parsedDate:yyyy-MM-dd}&dinnerSlotId={slotId}",
                null,
                cancellationToken);

            if (result == null)
            {
                return StatusCode(502, new
                {
                    message = ApiUnavailableMessage
                });
            }

            return new ContentResult
            {
                StatusCode = (int)result.StatusCode,
                ContentType = "application/json",
                Content = string.IsNullOrWhiteSpace(result.Body)
                    ? "{}"
                    : result.Body
            };
        }

        // =====================================================
        // BƯỚC 2: ĐIỀN THÔNG TIN CÁ NHÂN
        // GET để có thể tải lại trang; mọi giá trị đều được API
        // kiểm tra lại khi tạo đặt bàn.
        // =====================================================
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> Details(
            string? date,
            int slotId,
            int guests,
            int tableId,
            string? notes,
            CancellationToken cancellationToken)
        {
            if (!DateOnly.TryParseExact(
                    date, "yyyy-MM-dd", out var parsedDate) ||
                parsedDate < DateOnly.FromDateTime(DateTime.Now) ||
                !SlotNames.TryGetValue(slotId, out var slotName) ||
                guests < 1 || guests > 12 ||
                tableId <= 0)
            {
                TempData["BookingError"] =
                    "Thông tin đặt bàn không hợp lệ. Vui lòng chọn lại.";
                return RedirectToAction(nameof(Index));
            }

            var client = _httpClientFactory.CreateClient("RestaurantAPI");
            List<FloorPlanTableViewModel>? tables;

            try
            {
                tables = await client.GetFromJsonAsync<
                    List<FloorPlanTableViewModel>>(
                    "api/RestaurantTables/GetFloorPlan",
                    cancellationToken);
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is JsonException ||
                (ex is TaskCanceledException &&
                 !cancellationToken.IsCancellationRequested))
            {
                TempData["BookingError"] = ApiUnavailableMessage;
                return RedirectToAction(nameof(Index));
            }

            var table = tables?.FirstOrDefault(t => t.Id == tableId);

            if (table == null || table.Capacity < guests)
            {
                TempData["BookingError"] =
                    "Bàn đã chọn không phù hợp. Vui lòng chọn lại.";
                return RedirectToAction(nameof(Index));
            }

            var trimmedNotes = notes?.Trim();
            if (trimmedNotes?.Length > 500)
                trimmedNotes = trimmedNotes[..500];

            return View(new BookingDetailsViewModel
            {
                ReservationDate = parsedDate.ToString("yyyy-MM-dd"),
                DinnerSlotId = slotId,
                SlotName = slotName,
                GuestCount = guests,
                RestaurantTableId = table.Id,
                TableName = table.TableName,
                TableCapacity = table.Capacity,
                SpecialRequests = trimmedNotes,
                FullName = User.Identity?.Name ?? string.Empty,
                Email = User.FindFirst(
                    System.Security.Claims.ClaimTypes.Email)?.Value
                    ?? string.Empty
            });
        }

        // =====================================================
        // TẠO ĐẶT BÀN + LẤY LINK THANH TOÁN CỌC PAYOS
        // =====================================================
        [Authorize(Roles = "Customer")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [FromBody] BookingCreateRequest request,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                var error = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

                return BadRequest(new
                {
                    message = error ?? "Thông tin đặt bàn không hợp lệ."
                });
            }

            // Không gửi UserId: API lấy danh tính từ JWT.
            var result = await CallApiAsync(
                HttpMethod.Post,
                "api/Reservations/AddReservation",
                new
                {
                    ReservationDate = request.ReservationDate,
                    request.DinnerSlotId,
                    request.GuestCount,
                    request.RestaurantTableId,
                    request.SpecialRequests,
                    request.ContactName,
                    request.ContactPhone,
                    request.ContactEmail
                },
                cancellationToken);

            if (result == null)
            {
                return StatusCode(502, new
                {
                    message = ApiUnavailableMessage
                });
            }

            if (result.IsUnauthorized)
            {
                await HandleAuthFailureAsync(result);

                return Unauthorized(new
                {
                    message =
                        "Phiên đăng nhập đã hết hạn. " +
                        "Vui lòng đăng nhập lại.",
                    loginRequired = true
                });
            }

            if (!result.IsSuccess)
            {
                return StatusCode((int)result.StatusCode, new
                {
                    message = result.Message ??
                        "Không thể tạo đặt bàn. Vui lòng thử lại."
                });
            }

            try
            {
                using var doc = JsonDocument.Parse(result.Body);
                var root = doc.RootElement;
                var payment = root.GetProperty("payment");

                var checkoutUrl = payment
                    .GetProperty("checkoutUrl").GetString();

                if (!Uri.TryCreate(
                        checkoutUrl, UriKind.Absolute, out var uri) ||
                    uri.Scheme != Uri.UriSchemeHttps)
                {
                    return StatusCode(502, new
                    {
                        message = "Liên kết thanh toán không hợp lệ."
                    });
                }

                var reservationId = root
                    .GetProperty("reservationId").GetInt32();

                return Ok(new
                {
                    reservationId,
                    // Trang thanh toán QR của website (có đếm ngược 10 phút).
                    checkoutPath = Url.Action(
                        nameof(Checkout), new { id = reservationId }),
                    // Dự phòng: trang thanh toán của PayOS.
                    checkoutUrl = uri.ToString()
                });
            }
            catch (Exception ex) when (
                ex is JsonException ||
                ex is KeyNotFoundException ||
                ex is InvalidOperationException)
            {
                return StatusCode(502, new
                {
                    message = "Phản hồi từ máy chủ không hợp lệ."
                });
            }
        }

        // =====================================================
        // ĐẶT BÀN CỦA TÔI
        // =====================================================
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> MyReservations(
            CancellationToken cancellationToken)
        {
            var result = await CallApiAsync(
                HttpMethod.Get,
                "api/Reservations/MyReservations",
                null,
                cancellationToken);

            if (result == null)
            {
                ViewBag.Error = ApiUnavailableMessage;
                return View(new List<MyReservationItem>());
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (!result.IsSuccess)
            {
                ViewBag.Error = result.Message ??
                    "Không thể tải lịch sử đặt bàn.";
                return View(new List<MyReservationItem>());
            }

            var items = result.Read<MyReservationsEnvelope>()?.Data
                ?? new List<MyReservationItem>();

            // Với lượt đang Pending: lấy trạng thái giao dịch cọc.
            foreach (var item in items.Where(i => i.Status == "Pending"))
            {
                var deposit = await CallApiAsync(
                    HttpMethod.Get,
                    $"api/Payments/GetReservationDeposit/{item.Id}",
                    null,
                    cancellationToken);

                var info = deposit is { IsSuccess: true }
                    ? deposit.Read<DepositStatusViewModel>()
                    : null;

                if (info != null)
                {
                    item.CanPay = info.CanPay;
                    item.PaymentExpiresAtUtc = info.ExpiresAtUtc;
                }
            }

            return View(items);
        }

        [Authorize(Roles = "Customer")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(
            int id,
            CancellationToken cancellationToken)
        {
            if (id <= 0)
                return RedirectToAction(nameof(MyReservations));

            var result = await CallApiAsync(
                HttpMethod.Put,
                $"api/Reservations/CancelReservation/{id}",
                null,
                cancellationToken);

            if (result == null)
            {
                TempData["BookingError"] = ApiUnavailableMessage;
                return RedirectToAction(nameof(MyReservations));
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (result.IsSuccess)
                TempData["BookingSuccess"] =
                    result.Message ?? "Đã hủy đặt bàn.";
            else
                TempData["BookingError"] =
                    result.Message ?? "Không thể hủy đặt bàn.";

            return RedirectToAction(nameof(MyReservations));
        }

        // Tiếp tục thanh toán cọc cho lượt còn hạn:
        // mở lại trang QR (trang đó tự kiểm tra còn hiệu lực hay không).
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public IActionResult Pay(int id)
        {
            if (id <= 0)
                return RedirectToAction(nameof(MyReservations));

            return RedirectToAction(nameof(Checkout), new { id });
        }

        // =====================================================
        // BƯỚC 3: QUÉT QR PAYOS (giới hạn 10 phút)
        // =====================================================
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> Checkout(
            int id,
            CancellationToken cancellationToken)
        {
            if (id <= 0)
                return RedirectToAction(nameof(MyReservations));

            // Hai truy vấn độc lập: tải song song để giảm thời gian hiện trang QR.
            var depositTask = CallApiAsync(
                HttpMethod.Get,
                $"api/Payments/GetReservationDeposit/{id}",
                null,
                cancellationToken);
            var reservationTask = LoadReservationAsync(id, cancellationToken);
            var result = await depositTask;

            if (result == null)
            {
                TempData["BookingError"] = ApiUnavailableMessage;
                return RedirectToAction(nameof(MyReservations));
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            var deposit = result.IsSuccess
                ? result.Read<DepositStatusViewModel>()
                : null;

            if (deposit == null)
            {
                TempData["BookingError"] =
                    result.Message ?? "Không tìm thấy giao dịch đặt cọc.";
                return RedirectToAction(nameof(MyReservations));
            }

            // Đã thanh toán (webhook đã cập nhật) -> trang thành công.
            if (deposit.Status == "Succeeded")
                return RedirectToAction(nameof(PaymentSuccess), new { id });

            if (!deposit.CanPay)
            {
                TempData["BookingError"] =
                    "Đã hết thời gian giữ bàn hoặc giao dịch không còn " +
                    "hiệu lực. Vui lòng đặt bàn lại nếu cần.";
                return RedirectToAction(nameof(MyReservations));
            }

            return View(new CheckoutViewModel
            {
                Deposit = deposit,
                Reservation = await reservationTask,
                RemainingSeconds = Math.Max(0, deposit.RemainingSeconds)
            });
        }

        // JSON cho trang QR tự kiểm tra thanh toán (3 giây/lần).
        // Trạng thái luôn lấy từ database (đã cập nhật bởi webhook PayOS).
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> DepositStatus(
            int id,
            CancellationToken cancellationToken)
        {
            if (id <= 0)
                return BadRequest(new { message = "Mã đặt bàn không hợp lệ." });

            var result = await CallApiAsync(
                HttpMethod.Get,
                $"api/Payments/GetReservationDeposit/{id}",
                null,
                cancellationToken);

            if (result == null)
                return StatusCode(502, new { message = ApiUnavailableMessage });

            if (result.IsUnauthorized)
                return Unauthorized(new { loginRequired = true });

            if (!result.IsSuccess)
                return StatusCode((int)result.StatusCode, new
                {
                    message = result.Message ?? "Không tìm thấy giao dịch."
                });

            var info = result.Read<DepositStatusViewModel>();

            return Ok(new
            {
                status = info?.Status,
                reservationStatus = info?.ReservationStatus,
                canPay = info?.CanPay ?? false,
                remainingSeconds = info?.RemainingSeconds ?? 0,
                successUrl = Url.Action(nameof(PaymentSuccess), new { id })
            });
        }

        // =====================================================
        // THÔNG BÁO ĐẶT CỌC BÀN THÀNH CÔNG
        // Chỉ hiển thị khi database ghi nhận giao dịch Succeeded.
        // =====================================================
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> PaymentSuccess(
            int id,
            CancellationToken cancellationToken)
        {
            if (id <= 0)
                return RedirectToAction(nameof(MyReservations));

            var result = await CallApiAsync(
                HttpMethod.Get,
                $"api/Payments/GetReservationDeposit/{id}",
                null,
                cancellationToken);

            if (result == null)
            {
                TempData["BookingError"] = ApiUnavailableMessage;
                return RedirectToAction(nameof(MyReservations));
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            var deposit = result.IsSuccess
                ? result.Read<DepositStatusViewModel>()
                : null;

            if (deposit == null)
            {
                TempData["BookingError"] =
                    result.Message ?? "Không tìm thấy giao dịch đặt cọc.";
                return RedirectToAction(nameof(MyReservations));
            }

            if (deposit.Status != "Succeeded")
            {
                return deposit.CanPay
                    ? RedirectToAction(nameof(Checkout), new { id })
                    : RedirectToAction(nameof(MyReservations));
            }

            return View(new CheckoutViewModel
            {
                Deposit = deposit,
                Reservation = await LoadReservationAsync(
                    id, cancellationToken)
            });
        }

        private async Task<ReservationSummaryViewModel?> LoadReservationAsync(
            int id,
            CancellationToken cancellationToken)
        {
            var result = await CallApiAsync(
                HttpMethod.Get,
                $"api/Reservations/GetReservationById/{id}",
                null,
                cancellationToken);

            return result is { IsSuccess: true }
                ? result.Read<ReservationSummaryViewModel>()
                : null;
        }

        // =====================================================
        // TRANG SAU KHI PAYOS CHUYỂN KHÁCH VỀ
        // Chỉ hiển thị; trạng thái thật do webhook đã xác minh
        // cập nhật trong database (SRS 3.4, mục 15).
        // =====================================================
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> PaymentResult(
            long orderCode,
            CancellationToken cancellationToken)
        {
            ViewBag.OrderCode = orderCode;

            var info = await LoadDepositAsync(orderCode, cancellationToken);

            if (info.Redirect != null)
                return info.Redirect;

            if (info.Deposit is { Status: "Succeeded", ReservationId: > 0 })
                return RedirectToAction(
                    nameof(PaymentSuccess),
                    new { id = info.Deposit.ReservationId });

            return View(info.Deposit);
        }

        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> PaymentCancelled(
            long orderCode,
            CancellationToken cancellationToken)
        {
            ViewBag.OrderCode = orderCode;

            var info = await LoadDepositAsync(orderCode, cancellationToken);

            if (info.Redirect != null)
                return info.Redirect;

            return View(info.Deposit);
        }

        // JSON cho trang kết quả tự làm mới trạng thái.
        [Authorize(Roles = "Customer")]
        [HttpGet]
        public async Task<IActionResult> PaymentStatus(
            long orderCode,
            CancellationToken cancellationToken)
        {
            if (orderCode <= 0)
                return BadRequest(new { message = "Mã đơn không hợp lệ." });

            var result = await CallApiAsync(
                HttpMethod.Get,
                $"api/Payments/GetDepositByOrderCode/{orderCode}",
                null,
                cancellationToken);

            if (result == null)
                return StatusCode(502, new { message = ApiUnavailableMessage });

            if (result.IsUnauthorized)
                return Unauthorized(new { loginRequired = true });

            if (!result.IsSuccess)
                return StatusCode((int)result.StatusCode, new
                {
                    message = result.Message ?? "Không tìm thấy giao dịch."
                });

            var info = result.Read<DepositStatusViewModel>();

            return Ok(new
            {
                status = info?.Status,
                reservationStatus = info?.ReservationStatus,
                canPay = info?.CanPay ?? false
            });
        }

        private async Task<(DepositStatusViewModel? Deposit,
            IActionResult? Redirect)> LoadDepositAsync(
            long orderCode,
            CancellationToken cancellationToken)
        {
            if (orderCode <= 0)
                return (null, null);

            var result = await CallApiAsync(
                HttpMethod.Get,
                $"api/Payments/GetDepositByOrderCode/{orderCode}",
                null,
                cancellationToken);

            if (result == null)
            {
                ViewBag.Error = ApiUnavailableMessage;
                return (null, null);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return (null, failure);

            if (!result.IsSuccess)
            {
                ViewBag.Error = result.Message ??
                    "Không tìm thấy giao dịch đặt cọc.";
                return (null, null);
            }

            return (result.Read<DepositStatusViewModel>(), null);
        }
    }
}
