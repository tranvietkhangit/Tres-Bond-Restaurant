using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models.Manage;
using MVC_Restaurant.Services;

namespace MVC_Restaurant.Controllers
{
    // Khu vực nghiệp vụ của lễ tân (REC-01 đến REC-04).
    // Quyền hạn: xem lịch đặt bàn, ghi nhận khách đến, kết thúc bữa ăn,
    // theo dõi bàn. KHÔNG quản lý tài khoản/phân quyền, không đổi cấu hình
    // và không tự xác nhận giao dịch thanh toán.
    // Ẩn/hiện nút chỉ là giao diện: API vẫn kiểm tra quyền và trạng thái.
    [Authorize(Roles = "Receptionist,Admin")]
    public class ReceptionController : ApiControllerBase
    {
        public ReceptionController(RestaurantApiService api) : base(api)
        {
        }

        // =====================================================
        // REC-01: DASHBOARD LỄ TÂN
        // =====================================================

        [HttpGet]
        public async Task<IActionResult> Index(
            CancellationToken cancellationToken)
        {
            var model = new ReceptionDashboardViewModel();

            // Gọi hai API song song để giảm thời gian tải Dashboard.
            var reservationsTask = GetListAsync<ManageReservationRow>(
                "api/Reservations/GetAllReservations",
                wrapped: false,
                cancellationToken);

            var sessionsTask = GetListAsync<ManageSessionRow>(
                "api/DiningSessions/GetAllDiningSessions",
                wrapped: true,
                cancellationToken);

            await Task.WhenAll(reservationsTask, sessionsTask);

            // Mỗi biến chỉ được khai báo một lần.
            var reservations = await reservationsTask;
            var sessions = await sessionsTask;

            // Kiểm tra lỗi xác thực.
            if (reservations.Redirect != null)
                return reservations.Redirect;

            if (sessions.Redirect != null)
                return sessions.Redirect;

            // Kiểm tra dữ liệu API.
            if (reservations.Items == null || sessions.Items == null)
            {
                model.Error = reservations.Error ?? sessions.Error ??
                    "Không tải được dữ liệu lễ tân.";

                return View(model);
            }

            var today = DateTime.Today;

            // Danh sách đặt bàn hôm nay.
            model.Today = reservations.Items
                .Where(r => r.ReservationDateTime.Date == today)
                .OrderBy(r => r.ReservationDateTime)
                .ThenBy(r => r.TableName)
                .ToList();

            // Danh sách phiên dùng bữa đang hoạt động.
            model.ActiveSessions = sessions.Items
                .Where(s => s.Status == "Active")
                .OrderBy(s => s.StartedAt)
                .ToList();

            model.ActiveSessionByReservation =
                MapSessions(model.ActiveSessions);

            // Thống kê Dashboard.
            model.AwaitingDeposit =
                model.Today.Count(r => r.Status == "Pending");

            model.AwaitingArrival =
                model.Today.Count(r => r.Status == "Confirmed");

            model.CheckedIn =
                model.Today.Count(r => r.Status == "CheckedIn");

            model.ExpectedGuests = model.Today
                .Where(r => r.Status is "Confirmed" or "CheckedIn")
                .Sum(r => r.GuestCount);

            return View(model);
        }


        // =====================================================
        // REC-02 / REC-03: QUẢN LÝ ĐẶT BÀN VÀ TIẾP NHẬN KHÁCH
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Reservations(
            string? status,
            string? date,
            string? q,
            CancellationToken cancellationToken)
        {
            // Mặc định xem hôm nay; gửi date rỗng để xem mọi ngày.
            if (!Request.Query.ContainsKey("date"))
                date = DateTime.Today.ToString("yyyy-MM-dd");

            var model = new ReservationListViewModel
            {
                Status = status,
                Date = date,
                Query = q
            };

            var reservationsTask = GetListAsync<ManageReservationRow>(
                "api/Reservations/GetAllReservations",
                wrapped: false, cancellationToken);
            var sessionsTask = GetListAsync<ManageSessionRow>(
                "api/DiningSessions/GetAllDiningSessions",
                wrapped: true, cancellationToken);

            await Task.WhenAll(reservationsTask, sessionsTask);
            var reservations = await reservationsTask;
            var sessions = await sessionsTask;

            if (reservations.Redirect != null)
                return reservations.Redirect;
            if (sessions.Redirect != null)
                return sessions.Redirect;

            if (reservations.Items == null)
            {
                model.Error = reservations.Error ??
                    "Không tải được danh sách đặt bàn.";
                return View(model);
            }

            IEnumerable<ManageReservationRow> items = reservations.Items;

            if (!string.IsNullOrWhiteSpace(status))
                items = items.Where(r => r.Status == status);

            if (DateTime.TryParse(date, out var day))
                items = items.Where(r =>
                    r.ReservationDateTime.Date == day.Date);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var k = q.Trim();

                items = items.Where(r =>
                    $"#{r.Id}".Contains(
                        k, StringComparison.OrdinalIgnoreCase) ||
                    Contains(r.ContactName, k) ||
                    Contains(r.ContactPhone, k) ||
                    Contains(r.CustomerName, k) ||
                    Contains(r.CustomerEmail, k) ||
                    Contains(r.TableName, k));
            }

            model.Items = items
                .OrderBy(r => r.ReservationDateTime)
                .ThenBy(r => r.Id)
                .ToList();

            if (sessions.Items != null)
            {
                model.ActiveSessionByReservation = MapSessions(
                    sessions.Items.Where(s => s.Status == "Active"));
            }

            return View(model);
        }

        // Ghi nhận khách đã đến (Confirmed -> CheckedIn, tạo phiên dùng bữa).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CheckIn(
            int id, string? returnUrl, CancellationToken ct) =>
            ActionAsync(
                HttpMethod.Post,
                $"api/Reservations/CheckIn/{id}",
                id, "Lượt đặt", returnUrl, ct);

        // Hủy theo quy tắc nghiệp vụ do API kiểm tra (tiền cọc không
        // được hoàn tự động).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CancelReservation(
            int id, string? returnUrl, CancellationToken ct) =>
            ActionAsync(
                HttpMethod.Put,
                $"api/Reservations/CancelReservation/{id}",
                id, "Lượt đặt", returnUrl, ct);

        // Không còn action EndSession: phiên chỉ kết thúc trong quy trình thanh toán.

        // =====================================================
        // REC-04: THEO DÕI BÀN ĂN
        // Chỉ hiển thị trạng thái do hệ thống ghi nhận (Status của bàn
        // và phiên dùng bữa đang hoạt động); không tự suy ra "trống"
        // từ lịch đặt bàn.
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Tables(
            CancellationToken cancellationToken)
        {
            var model = new ReceptionTablesViewModel();

            var tablesTask = GetListAsync<ManageTableRow>(
                "api/RestaurantTables/GetAllTables",
                wrapped: false, cancellationToken);
            var sessionsTask = GetListAsync<ManageSessionRow>(
                "api/DiningSessions/GetAllDiningSessions",
                wrapped: true, cancellationToken);

            await Task.WhenAll(tablesTask, sessionsTask);
            var tables = await tablesTask;
            var sessions = await sessionsTask;

            if (tables.Redirect != null)
                return tables.Redirect;
            if (sessions.Redirect != null)
                return sessions.Redirect;

            if (tables.Items == null || sessions.Items == null)
            {
                model.Error = tables.Error ?? sessions.Error ??
                    "Không tải được tình trạng bàn.";
                return View(model);
            }

            model.Tables = tables.Items
                .OrderBy(t => t.TableName)
                .ToList();

            model.ActiveSessions = sessions.Items
                .Where(s => s.Status == "Active")
                .ToList();

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Orders(int sessionId, CancellationToken ct)
        {
            if (sessionId <= 0) return BadRequest();
            var model = new ReceptionOrderViewModel { SessionId = sessionId };
            var sessions = await GetListAsync<ManageSessionRow>(
                "api/DiningSessions/GetAllDiningSessions", true, ct);
            if (sessions.Redirect != null) return sessions.Redirect;
            if (sessions.Items == null || !sessions.Items.Any(x => x.Id == sessionId && x.Status == "Active"))
                return NotFound("Không tìm thấy phiên dùng bữa đang hoạt động.");
            var menusTask = GetListAsync<ManageMenuRow>("api/Menus/GetAllMenus", false, ct);
            var ordersTask = GetListAsync<ReceptionOrderRow>(
                $"api/Orders/GetOrdersByDiningSession/{sessionId}", false, ct);
            await Task.WhenAll(menusTask, ordersTask);
            var menus = await menusTask;
            var orders = await ordersTask;
            if (menus.Redirect != null) return menus.Redirect;
            if (orders.Redirect != null) return orders.Redirect;
            model.Menus = menus.Items?.Where(x => x.IsAvailable).ToList() ?? new();
            model.Orders = orders.Items ?? new();
            model.Error = menus.Error ?? orders.Error;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddOrder(int sessionId, int menuId, int quantity, CancellationToken ct)
        {
            if (sessionId <= 0 || menuId <= 0 || quantity < 1 || quantity > 100) return BadRequest();
            var result = await CallApiAsync(HttpMethod.Post, "api/Orders/CreateOrder",
                new { DiningSessionId = sessionId, Items = new[] { new { MenuId = menuId, Quantity = quantity } } }, ct);
            if (result == null) TempData["ManageError"] = ApiUnavailableMessage;
            else if (!result.IsSuccess) TempData["ManageError"] = result.Message ?? "Không thêm được món.";
            else TempData["ManageSuccess"] = "Đã ghi nhận món vào order.";
            return RedirectToAction(nameof(Orders), new { sessionId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddMultipleOrders(int sessionId, int[] menuId, int[] quantity, CancellationToken ct)
        {
            if (sessionId <= 0 || menuId.Length == 0 || menuId.Length != quantity.Length || menuId.Length > 100 ||
                menuId.Any(x => x <= 0) || quantity.Any(x => x < 0 || x > 100)) return BadRequest();
            var items = menuId.Zip(quantity, (id, qty) => new { MenuId = id, Quantity = qty })
                .Where(x => x.Quantity > 0).ToArray();
            if (items.Length == 0) TempData["ManageError"] = "Hãy chọn ít nhất một món.";
            else
            {
                var result = await CallApiAsync(HttpMethod.Post, "api/Orders/CreateOrder",
                    new { DiningSessionId = sessionId, Items = items }, ct);
                TempData[result?.IsSuccess == true ? "ManageSuccess" : "ManageError"] =
                    result?.IsSuccess == true ? "Đã gửi order gồm nhiều món." : result?.Message ?? "Không tạo được order.";
            }
            return RedirectToAction(nameof(Orders), new { sessionId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> OrderStatus(int sessionId, int orderId, string status, CancellationToken ct)
        {
            if (sessionId <= 0 || orderId <= 0 || (status != "Preparing" && status != "Served" && status != "Cancelled")) return BadRequest();
            var result = await CallApiAsync(HttpMethod.Put, $"api/Orders/UpdateOrderStatus/{orderId}", status, ct);
            TempData[result?.IsSuccess == true ? "ManageSuccess" : "ManageError"] =
                result?.IsSuccess == true ? "Đã cập nhật trạng thái món." : result?.Message ?? "Không cập nhật được order.";
            return RedirectToAction(nameof(Orders), new { sessionId });
        }

        [HttpGet]
        public async Task<IActionResult> CheckoutPreview(int sessionId, CancellationToken ct)
        {
            if (sessionId <= 0) return BadRequest();
            var result = await CallApiAsync(HttpMethod.Get,
                $"api/Invoices/PreviewCheckout/{sessionId}", null, ct);
            if (result == null) return Content(ApiUnavailableMessage);
            var authFailure = await HandleAuthFailureAsync(result);
            if (authFailure != null) return authFailure;
            if (!result.IsSuccess) return Content(result.Message ?? "Không thể tải hóa đơn.");
            var model = result.Read<ReceptionCheckoutPreview>();
            return model == null ? Content("Dữ liệu hóa đơn không hợp lệ.") : View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckoutCash(int sessionId, CancellationToken ct)
        {
            if (sessionId <= 0) return BadRequest();
            var result = await CallApiAsync(HttpMethod.Post, $"api/Invoices/CheckoutCash/{sessionId}", null, ct);
            if (result == null) return Content(ApiUnavailableMessage);
            var authFailure = await HandleAuthFailureAsync(result);
            if (authFailure != null) return authFailure;
            TempData[result.IsSuccess ? "ManageSuccess" : "ManageError"] =
                result.IsSuccess ? "Đã thu tiền mặt, trừ cọc và kết thúc phiên dùng bữa." :
                result.Message ?? "Không thể thanh toán hóa đơn.";
            return result.IsSuccess ? RedirectToAction(nameof(Index)) :
                RedirectToAction(nameof(CheckoutPreview), new { sessionId });
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckoutPayOS(int sessionId, CancellationToken ct)
        {
            if (sessionId <= 0) return BadRequest();
            var result = await CallApiAsync(HttpMethod.Post,
                $"api/Payments/StartReceptionCheckout/{sessionId}", null, ct);
            if (result == null) return Content(ApiUnavailableMessage);
            var auth = await HandleAuthFailureAsync(result);
            if (auth != null) return auth;
            TempData[result.IsSuccess ? "ManageSuccess" : "ManageError"] =
                result.IsSuccess ? "Đã tạo QR PayOS." : result.Message ?? "Không tạo được QR.";
            return RedirectToAction(nameof(CheckoutPayOSStatus), new { sessionId });
        }

        [HttpGet]
        public async Task<IActionResult> CheckoutPayOSStatus(int sessionId, CancellationToken ct)
        {
            if (sessionId <= 0) return BadRequest();
            var result = await CallApiAsync(HttpMethod.Get,
                $"api/Payments/ReceptionCheckoutStatus/{sessionId}", null, ct);
            if (result == null) return Content(ApiUnavailableMessage);
            var auth = await HandleAuthFailureAsync(result);
            if (auth != null) return auth;
            if (!result.IsSuccess) return RedirectToAction(nameof(CheckoutPreview), new { sessionId });
            ViewBag.SessionId = sessionId;
            return View(result.Read<System.Text.Json.JsonElement>());
        }

        [HttpGet]
        public async Task<IActionResult> CheckoutPayOSPoll(int sessionId, CancellationToken ct)
        {
            if (sessionId <= 0) return BadRequest();
            var result = await CallApiAsync(HttpMethod.Get,
                $"api/Payments/ReceptionCheckoutStatus/{sessionId}", null, ct);
            if (result == null) return StatusCode(503, new { message = "API chưa sẵn sàng." });
            var auth = await HandleAuthFailureAsync(result);
            if (auth != null) return Unauthorized();
            if (!result.IsSuccess) return StatusCode(502, new { message = result.Message ?? "Không kiểm tra được thanh toán." });
            return Json(result.Read<System.Text.Json.JsonElement>());
        }

        // =====================================================
        // TIỆN ÍCH
        // =====================================================
        private static bool Contains(string? value, string keyword) =>
            value?.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            ?? false;

        // reservationId -> sessionId của phiên đang hoạt động.
        private static Dictionary<int, int> MapSessions(
            IEnumerable<ManageSessionRow> active) =>
            active
                .Where(s => s.ReservationId.HasValue)
                .GroupBy(s => s.ReservationId!.Value)
                .ToDictionary(g => g.Key, g => g.First().Id);

        private async Task<(List<T>? Items, IActionResult? Redirect,
            string? Error)> GetListAsync<T>(
            string url,
            bool wrapped,
            CancellationToken cancellationToken)
        {
            var result = await CallApiAsync(
                HttpMethod.Get, url, null, cancellationToken);

            if (result == null)
                return (null, null, ApiUnavailableMessage);

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return (null, failure, null);

            if (!result.IsSuccess)
                return (null, null, result.Message);

            var items = wrapped
                ? result.Read<ApiListEnvelope<T>>()?.Data
                : result.Read<List<T>>();

            return (items, null, items == null
                ? "Dữ liệu từ máy chủ không hợp lệ."
                : null);
        }

        private async Task<IActionResult> ActionAsync(
            HttpMethod method,
            string url,
            int id,
            string label,
            string? returnUrl,
            CancellationToken cancellationToken)
        {
            var back = !string.IsNullOrWhiteSpace(returnUrl) &&
                       Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : Url.Action(nameof(Reservations))!;

            if (id <= 0)
                return LocalRedirect(back);

            var result = await CallApiAsync(
                method, url, null, cancellationToken);

            if (result == null)
            {
                TempData["ManageError"] = ApiUnavailableMessage;
                return LocalRedirect(back);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (result.IsSuccess)
                TempData["ManageSuccess"] =
                    $"{label} #{id}: {result.Message ?? "Thao tác thành công."}";
            else
                TempData["ManageError"] =
                    $"{label} #{id}: {result.Message ?? "Thao tác không thành công."}";

            return LocalRedirect(back);
        }
    }
}
