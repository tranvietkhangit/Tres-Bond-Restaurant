using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models.Manage;
using MVC_Restaurant.Services;

namespace MVC_Restaurant.Controllers
{
    // Khu vực quản trị dành riêng cho Admin (SRS 3.6).
    // Lễ tân dùng ReceptionController (khu vực nghiệp vụ riêng).
    // Việc ẩn/hiện nút chỉ là giao diện: API vẫn kiểm tra quyền và
    // trạng thái cho mọi thao tác.
    [Authorize(Roles = "Admin")]
    public class ManageController : ApiControllerBase
    {
        private static readonly string[] AssignableRoles =
            { "Admin", "Receptionist", "Customer" };

        private readonly IConfiguration _configuration;

        public ManageController(
            RestaurantApiService api,
            IConfiguration configuration) : base(api)
        {
            _configuration = configuration;
        }

        // Địa chỉ gốc của API, dùng để hiển thị ảnh món (/images/menus/...).
        private string ApiBase =>
            (_configuration["ApiSettings:BaseUrl"] ?? string.Empty)
                .TrimEnd('/');

        // =====================================================
        // TỔNG QUAN
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Index(
            CancellationToken cancellationToken)
        {
            var model = new DashboardViewModel();

            var reservationsResult = await CallApiAsync(
                HttpMethod.Get,
                "api/Reservations/GetAllReservations",
                null,
                cancellationToken);

            var transactionsResult = await CallApiAsync(
                HttpMethod.Get,
                "api/Payments/GetAllTransactions",
                null,
                cancellationToken);

            if (reservationsResult == null || transactionsResult == null)
            {
                model.Error = ApiUnavailableMessage;
                return View(model);
            }

            var failure =
                await HandleAuthFailureAsync(reservationsResult) ??
                await HandleAuthFailureAsync(transactionsResult);

            if (failure != null)
                return failure;

            var reservations = reservationsResult.IsSuccess
                ? reservationsResult.Read<List<ManageReservationRow>>()
                : null;

            var transactions = transactionsResult.IsSuccess
                ? transactionsResult.Read<List<ManageTransactionRow>>()
                : null;

            if (reservations == null || transactions == null)
            {
                model.Error = "Không tải được dữ liệu tổng quan.";
                return View(model);
            }

            model.ReservationStatusCounts = reservations
                .GroupBy(r => r.Status ?? "Unknown")
                .ToDictionary(g => g.Key, g => g.Count());
            var today = DateTime.Today;

            var todays = reservations
                .Where(r => r.ReservationDateTime.Date == today)
                .ToList();

            model.TodayTotal = todays.Count(r =>
                r.Status is "Pending" or "Confirmed" or "CheckedIn"
                    or "Completed");
            model.TodayConfirmed =
                todays.Count(r => r.Status == "Confirmed");
            model.TodayCheckedIn =
                todays.Count(r => r.Status == "CheckedIn");
            model.PendingDeposit =
                reservations.Count(r => r.Status == "Pending");
            model.PendingPayments = transactions.Count(t =>
                t.Status == "Pending" && t.TransactionType == "Payment");
            model.ReconciliationCount =
                transactions.Count(t => t.NeedsReconciliation);
            // Doanh thu thống nhất trong Dashboard, dùng thời điểm giao dịch hoàn tất.
            var fromText = Request.Query["from"].ToString();
            var toText = Request.Query["to"].ToString();
            var from = DateTime.TryParse(fromText, out var fromDate) ? fromDate.Date : new DateTime(today.Year, today.Month, 1);
            var to = DateTime.TryParse(toText, out var toDate) ? toDate.Date : today;
            if (to < from) { var swap = from; from = to; to = swap; }
            ViewBag.RevenueFrom = from.ToString("yyyy-MM-dd");
            ViewBag.RevenueTo = to.ToString("yyyy-MM-dd");
            var selected = transactions.Where(t => (t.CompletedAt ?? t.CreatedAt).Date >= from && (t.CompletedAt ?? t.CreatedAt).Date <= to).ToList();
            var paid = selected.Where(t => t.Status == "Succeeded" && t.TransactionType == "Payment").ToList();
            var refund = selected.Where(t => t.Status == "Succeeded" && t.TransactionType == "Refund").Sum(t => t.Amount);
            model.Revenue.TotalRevenue = paid.Sum(t => t.Amount) - refund;
            model.Revenue.DepositRevenue = paid.Where(t => t.ReservationId.HasValue).Sum(t => t.Amount);
            model.Revenue.InvoiceRevenue = paid.Where(t => t.InvoiceId.HasValue).Sum(t => t.Amount);
            model.Revenue.SuccessfulTransactions = paid.Count;
            model.Revenue.PendingTransactions = selected.Count(t => t.Status == "Pending");
            model.Revenue.Days = paid.GroupBy(t => (t.CompletedAt ?? t.CreatedAt).Date)
                .Select(g => new RevenueDayRow { Day = g.Key, Amount = g.Sum(t => t.Amount), Count = g.Count() })
                .OrderBy(x => x.Day).ToList();

            return View(model);
        }

        [HttpGet]
        public IActionResult Revenue() => RedirectToAction(nameof(Index));

        // =====================================================
        // ĐẶT BÀN
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Reservations(
            string? status,
            string? date,
            string? q,
            CancellationToken cancellationToken)
        {
            // Mặc định xem các lượt đặt của hôm nay;
            // gửi date rỗng để xem toàn bộ.
            if (!Request.Query.ContainsKey("date"))
                date = DateTime.Today.ToString("yyyy-MM-dd");

            var model = new ReservationListViewModel
            {
                Status = status,
                Date = date,
                Query = q
            };

            var result = await CallApiAsync(
                HttpMethod.Get,
                "api/Reservations/GetAllReservations",
                null,
                cancellationToken);

            if (result == null)
            {
                model.Error = ApiUnavailableMessage;
                return View(model);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (!result.IsSuccess)
            {
                model.Error = result.Message ??
                    "Không tải được danh sách đặt bàn.";
                return View(model);
            }

            IEnumerable<ManageReservationRow> items =
                result.Read<List<ManageReservationRow>>() ??
                new List<ManageReservationRow>();

            if (!string.IsNullOrWhiteSpace(status))
                items = items.Where(r => r.Status == status);

            if (DateTime.TryParse(date, out var day))
                items = items.Where(r =>
                    r.ReservationDateTime.Date == day.Date);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var keyword = q.Trim();

                items = items.Where(r =>
                    $"#{r.Id}".Contains(
                        keyword, StringComparison.OrdinalIgnoreCase) ||
                    (r.CustomerName?.Contains(
                        keyword, StringComparison.OrdinalIgnoreCase)
                        ?? false) ||
                    (r.CustomerEmail?.Contains(
                        keyword, StringComparison.OrdinalIgnoreCase)
                        ?? false) ||
                    (r.TableName?.Contains(
                        keyword, StringComparison.OrdinalIgnoreCase)
                        ?? false));
            }

            model.Items = items
                .OrderBy(r => r.ReservationDateTime)
                .ThenBy(r => r.Id)
                .ToList();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> ConfirmReservation(
            int id, string? returnUrl, CancellationToken ct) =>
            ReservationActionAsync(
                HttpMethod.Put,
                $"api/Reservations/ConfirmReservation/{id}",
                id, returnUrl, ct);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CheckIn(
            int id, string? returnUrl, CancellationToken ct) =>
            ReservationActionAsync(
                HttpMethod.Post,
                $"api/Reservations/CheckIn/{id}",
                id, returnUrl, ct);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CancelReservation(
            int id, string? returnUrl, CancellationToken ct) =>
            ReservationActionAsync(
                HttpMethod.Put,
                $"api/Reservations/CancelReservation/{id}",
                id, returnUrl, ct);

        private async Task<IActionResult> ReservationActionAsync(
            HttpMethod method,
            string url,
            int id,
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
                    $"#{id}: {result.Message ?? "Thao tác thành công."}";
            else
                TempData["ManageError"] =
                    $"#{id}: {result.Message ?? "Thao tác không thành công."}";

            return LocalRedirect(back);
        }

        // =====================================================
        // GIAO DỊCH (chỉ xem; hoàn tiền/sửa giao dịch chưa thuộc phạm vi)
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Transactions(
            string? status,
            string? kind,
            CancellationToken cancellationToken)
        {
            var model = new TransactionListViewModel
            {
                Status = status,
                Kind = kind
            };

            var result = await CallApiAsync(
                HttpMethod.Get,
                "api/Payments/GetAllTransactions",
                null,
                cancellationToken);

            if (result == null)
            {
                model.Error = ApiUnavailableMessage;
                return View(model);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (!result.IsSuccess)
            {
                model.Error = result.Message ??
                    "Không tải được danh sách giao dịch.";
                return View(model);
            }

            var all = result.Read<List<ManageTransactionRow>>() ??
                new List<ManageTransactionRow>();

            model.ReconciliationCount =
                all.Count(t => t.NeedsReconciliation);

            IEnumerable<ManageTransactionRow> items = all;

            if (!string.IsNullOrWhiteSpace(status))
                items = items.Where(t => t.Status == status);

            items = kind switch
            {
                "deposit" => items.Where(t => t.ReservationId.HasValue),
                "invoice" => items.Where(t => t.InvoiceId.HasValue),
                "reconcile" => items.Where(t => t.NeedsReconciliation),
                _ => items
            };

            model.Items = items
                .OrderByDescending(t => t.CreatedAt)
                .ToList();

            return View(model);
        }

        // =====================================================
        // NGƯỜI DÙNG VÀ VAI TRÒ (chỉ Admin)
        // =====================================================
        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> Users(
            string? keyword,
            int page = 1,
            CancellationToken cancellationToken = default)
        {
            if (page < 1)
                page = 1;

            var model = new UsersViewModel
            {
                Keyword = keyword,
                CurrentUserId =
                    User.FindFirstValue(ClaimTypes.NameIdentifier)
            };

            var url = $"api/Users?page={page}&pageSize=10";

            if (!string.IsNullOrWhiteSpace(keyword))
                url += $"&keyword={Uri.EscapeDataString(keyword.Trim())}";

            var result = await CallApiAsync(
                HttpMethod.Get, url, null, cancellationToken);

            if (result == null)
            {
                model.Error = ApiUnavailableMessage;
                return View(model);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (!result.IsSuccess)
            {
                model.Error = result.Message ??
                    "Không tải được danh sách người dùng.";
                return View(model);
            }

            model.Data = result.Read<ManageUsersPage>() ??
                new ManageUsersPage();

            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateUserRole(
            string id,
            string role,
            string? keyword,
            int page = 1,
            CancellationToken cancellationToken = default)
        {
            var back = RedirectToAction(
                nameof(Users), new { keyword, page });

            if (string.IsNullOrWhiteSpace(id) ||
                !AssignableRoles.Contains(role))
            {
                TempData["ManageError"] = "Vai trò không hợp lệ.";
                return back;
            }

            var result = await CallApiAsync(
                HttpMethod.Put,
                $"api/Users/{Uri.EscapeDataString(id)}/role",
                new { Role = role },
                cancellationToken);

            if (result == null)
            {
                TempData["ManageError"] = ApiUnavailableMessage;
                return back;
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (result.IsSuccess)
                TempData["ManageSuccess"] =
                    result.Message ?? "Đã cập nhật vai trò.";
            else
                TempData["ManageError"] =
                    result.Message ?? "Không thể cập nhật vai trò.";

            return back;
        }

        // =====================================================
        // THỰC ĐƠN (ADM-04)
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Menus(
            int? categoryId,
            string? keyword,
            CancellationToken cancellationToken)
        {
            var model = new MenuListViewModel
            {
                CategoryId = categoryId,
                Keyword = keyword,
                ApiBase = ApiBase
            };

            var menusResult = await CallApiAsync(
                HttpMethod.Get, "api/Menus/GetAllMenus",
                null, cancellationToken);

            var categoriesResult = await CallApiAsync(
                HttpMethod.Get, "api/Categories/GetAllCategories",
                null, cancellationToken);

            if (menusResult == null || categoriesResult == null)
            {
                model.Error = ApiUnavailableMessage;
                return View(model);
            }

            var failure =
                await HandleAuthFailureAsync(menusResult) ??
                await HandleAuthFailureAsync(categoriesResult);

            if (failure != null)
                return failure;

            var menus = menusResult.IsSuccess
                ? menusResult.Read<List<ManageMenuRow>>()
                : null;

            if (menus == null)
            {
                model.Error = menusResult.Message ??
                    "Không tải được thực đơn.";
                return View(model);
            }

            model.Categories =
                categoriesResult.Read<List<ManageCategoryRow>>() ??
                new List<ManageCategoryRow>();

            IEnumerable<ManageMenuRow> items = menus;

            if (categoryId.HasValue)
                items = items.Where(m => m.CategoryId == categoryId.Value);

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var k = keyword.Trim();
                items = items.Where(m =>
                    m.Name.Contains(k, StringComparison.OrdinalIgnoreCase));
            }

            model.Items = items
                .OrderBy(m => m.Category?.Name)
                .ThenBy(m => m.Name)
                .ToList();

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> MenuCreate(
            CancellationToken cancellationToken)
        {
            var model = new MenuFormViewModel { ApiBase = ApiBase };

            var failure = await LoadCategoriesAsync(model, cancellationToken);
            if (failure != null)
                return failure;

            ViewData["FormTitle"] = "Thêm món mới";
            return View("MenuForm", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> MenuCreate(
            MenuFormViewModel model,
            IFormFile? imageFile,
            CancellationToken cancellationToken) =>
            SaveMenuAsync(null, model, imageFile, cancellationToken);

        [HttpGet]
        public async Task<IActionResult> MenuEdit(
            int id,
            CancellationToken cancellationToken)
        {
            if (id <= 0)
                return RedirectToAction(nameof(Menus));

            var result = await CallApiAsync(
                HttpMethod.Get, $"api/Menus/GetMenuById/{id}",
                null, cancellationToken);

            if (result == null)
            {
                TempData["ManageError"] = ApiUnavailableMessage;
                return RedirectToAction(nameof(Menus));
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            var menu = result.IsSuccess ? result.Read<ManageMenuRow>() : null;

            if (menu == null)
            {
                TempData["ManageError"] =
                    result.Message ?? "Không tìm thấy món.";
                return RedirectToAction(nameof(Menus));
            }

            var model = new MenuFormViewModel
            {
                Id = menu.Id,
                Name = menu.Name,
                Description = menu.Description,
                Price = menu.Price,
                IsAvailable = menu.IsAvailable,
                CategoryId = menu.CategoryId,
                ImageUrl = menu.ImageUrl,
                ApiBase = ApiBase
            };

            var catFailure = await LoadCategoriesAsync(model, cancellationToken);
            if (catFailure != null)
                return catFailure;

            ViewData["FormTitle"] = "Sửa món";
            return View("MenuForm", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> MenuEdit(
            int id,
            MenuFormViewModel model,
            IFormFile? imageFile,
            CancellationToken cancellationToken) =>
            SaveMenuAsync(id, model, imageFile, cancellationToken);

        // Ngừng/mở lại phục vụ: cập nhật qua API, không xóa dữ liệu.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MenuToggle(
            int id,
            string? returnUrl,
            CancellationToken cancellationToken)
        {
            var back = SafeBack(returnUrl, nameof(Menus));

            var get = await CallApiAsync(
                HttpMethod.Get, $"api/Menus/GetMenuById/{id}",
                null, cancellationToken);

            if (get == null)
            {
                TempData["ManageError"] = ApiUnavailableMessage;
                return LocalRedirect(back);
            }

            var menu = get.IsSuccess ? get.Read<ManageMenuRow>() : null;

            if (menu == null)
            {
                TempData["ManageError"] = get.Message ?? "Không tìm thấy món.";
                return LocalRedirect(back);
            }

            using var form = BuildMenuForm(
                menu.Id, menu.Name, menu.Description, menu.Price,
                !menu.IsAvailable, menu.CategoryId, null);

            var result = await CallApiContentAsync(
                HttpMethod.Put, $"api/Menus/UpdateMenu/{id}",
                form, cancellationToken);

            return await FinishAsync(
                result,
                menu.IsAvailable
                    ? $"Đã ngừng phục vụ “{menu.Name}”."
                    : $"Đã mở lại phục vụ “{menu.Name}”.",
                back);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MenuDelete(
            int id,
            string? returnUrl,
            CancellationToken cancellationToken)
        {
            var back = SafeBack(returnUrl, nameof(Menus));

            if (id <= 0)
                return LocalRedirect(back);

            var result = await CallApiAsync(
                HttpMethod.Delete, $"api/Menus/DeleteMenu/{id}",
                null, cancellationToken);

            return await FinishAsync(result, "Đã xóa món.", back);
        }

        private async Task<IActionResult> SaveMenuAsync(
            int? id,
            MenuFormViewModel model,
            IFormFile? imageFile,
            CancellationToken cancellationToken)
        {
            model.ApiBase = ApiBase;
            ViewData["FormTitle"] = id.HasValue ? "Sửa món" : "Thêm món mới";

            if (id.HasValue)
                model.Id = id.Value;

            var catFailure = await LoadCategoriesAsync(model, cancellationToken);
            if (catFailure != null)
                return catFailure;

            if (imageFile is { Length: > 0 })
            {
                var allowed = new[]
                {
                    "image/jpeg", "image/png", "image/webp"
                };

                if (!allowed.Contains(
                        imageFile.ContentType,
                        StringComparer.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(
                        "", "Ảnh phải là JPG, PNG hoặc WEBP.");
                }
                else if (imageFile.Length > 5 * 1024 * 1024)
                {
                    ModelState.AddModelError(
                        "", "Ảnh không được vượt quá 5 MB.");
                }
            }

            if (!ModelState.IsValid)
                return View("MenuForm", model);

            using var form = BuildMenuForm(
                id, model.Name, model.Description, model.Price,
                model.IsAvailable, model.CategoryId, imageFile);

            var result = id.HasValue
                ? await CallApiContentAsync(
                    HttpMethod.Put, $"api/Menus/UpdateMenu/{id.Value}",
                    form, cancellationToken)
                : await CallApiContentAsync(
                    HttpMethod.Post, "api/Menus/AddMenu",
                    form, cancellationToken);

            if (result == null)
            {
                model.Error = ApiUnavailableMessage;
                return View("MenuForm", model);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (!result.IsSuccess)
            {
                model.Error = result.Message ?? "Không thể lưu món.";
                return View("MenuForm", model);
            }

            TempData["ManageSuccess"] = id.HasValue
                ? $"Đã cập nhật “{model.Name.Trim()}”."
                : $"Đã thêm “{model.Name.Trim()}”.";

            return RedirectToAction(nameof(Menus));
        }

        private async Task<IActionResult?> LoadCategoriesAsync(
            MenuFormViewModel model,
            CancellationToken cancellationToken)
        {
            var result = await CallApiAsync(
                HttpMethod.Get, "api/Categories/GetAllCategories",
                null, cancellationToken);

            if (result == null)
            {
                model.Error = ApiUnavailableMessage;
                return null;
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            model.Categories =
                result.Read<List<ManageCategoryRow>>() ??
                new List<ManageCategoryRow>();

            return null;
        }

        private static MultipartFormDataContent BuildMenuForm(
            int? id,
            string name,
            string? description,
            decimal price,
            bool isAvailable,
            int categoryId,
            IFormFile? image)
        {
            var form = new MultipartFormDataContent();

            if (id.HasValue)
            {
                form.Add(new StringContent(
                    id.Value.ToString(CultureInfo.InvariantCulture)), "Id");
            }

            form.Add(new StringContent(name.Trim()), "Name");
            form.Add(new StringContent(description?.Trim() ?? ""),
                "Description");
            form.Add(new StringContent(
                price.ToString(CultureInfo.InvariantCulture)), "Price");
            form.Add(new StringContent(isAvailable ? "true" : "false"),
                "IsAvailable");
            form.Add(new StringContent(
                categoryId.ToString(CultureInfo.InvariantCulture)),
                "CategoryId");

            if (image is { Length: > 0 })
            {
                var file = new StreamContent(image.OpenReadStream());
                file.Headers.ContentType =
                    new MediaTypeHeaderValue(image.ContentType);
                form.Add(file, "ImageFile", image.FileName);
            }

            return form;
        }

        // =====================================================
        // NGÀY NGHỈ CỦA NHÀ HÀNG (ADM-05)
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Closures(
            CancellationToken cancellationToken)
        {
            var model = new ClosuresViewModel();

            var result = await CallApiAsync(
                HttpMethod.Get, "api/RestaurantClosures",
                null, cancellationToken);

            if (result == null)
            {
                model.Error = ApiUnavailableMessage;
                return View(model);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (!result.IsSuccess)
            {
                model.Error = result.Message ??
                    "Không tải được danh sách ngày nghỉ.";
                return View(model);
            }

            var today = DateOnly.FromDateTime(DateTime.Now);

            model.Items =
                (result.Read<ApiListEnvelope<ManageClosureRow>>()?.Data ??
                    new List<ManageClosureRow>())
                .Where(c => c.ClosureDate >= today)
                .OrderBy(c => c.ClosureDate)
                .ToList();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ClosureCreate(
            string? date,
            string? reason,
            CancellationToken cancellationToken)
        {
            if (!DateOnly.TryParseExact(
                    date, "yyyy-MM-dd", out var parsed))
            {
                TempData["ManageError"] = "Vui lòng chọn ngày nghỉ hợp lệ.";
                return RedirectToAction(nameof(Closures));
            }

            var result = await CallApiAsync(
                HttpMethod.Post,
                "api/RestaurantClosures",
                new
                {
                    ClosureDate = parsed.ToString("yyyy-MM-dd"),
                    Reason = string.IsNullOrWhiteSpace(reason)
                        ? null
                        : reason.Trim()
                },
                cancellationToken);

            return await FinishAsync(
                result,
                $"Đã thêm ngày nghỉ {parsed:dd/MM/yyyy}.",
                Url.Action(nameof(Closures))!);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ClosureDelete(
            int id,
            CancellationToken cancellationToken)
        {
            if (id <= 0)
                return RedirectToAction(nameof(Closures));

            var result = await CallApiAsync(
                HttpMethod.Delete, $"api/RestaurantClosures/{id}",
                null, cancellationToken);

            return await FinishAsync(
                result, "Đã xóa ngày nghỉ.", Url.Action(nameof(Closures))!);
        }

        // =====================================================
        // BÀN ĂN (ADM-05): chỉ sửa sức chứa và bật/tắt hoạt động.
        // Trạng thái bàn do quy trình check-in/kết thúc bữa ăn cập nhật.
        // =====================================================
        [HttpGet]
        public async Task<IActionResult> Tables(
            CancellationToken cancellationToken)
        {
            var model = new TableAdminViewModel();

            var result = await CallApiAsync(
                HttpMethod.Get, "api/RestaurantTables/GetAllTables",
                null, cancellationToken);

            if (result == null)
            {
                model.Error = ApiUnavailableMessage;
                return View(model);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (!result.IsSuccess)
            {
                model.Error = result.Message ?? "Không tải được danh sách bàn.";
                return View(model);
            }

            model.Tables = (result.Read<List<ManageTableRow>>() ??
                new List<ManageTableRow>())
                .OrderBy(t => t.TableName)
                .ToList();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TablesSaveAll(
            List<ManageTableRow> tables, CancellationToken cancellationToken)
        {
            var back = Url.Action(nameof(Tables))!;
            if (tables == null || tables.Count == 0)
            {
                TempData["ManageError"] = "Không có dữ liệu bàn.";
                return LocalRedirect(back);
            }
            var payload = tables.Select(t => new
            {
                t.Id,
                t.Capacity,
                t.IsActive,
                t.DepositAmount
            }).ToList();
            var result = await CallApiAsync(HttpMethod.Put,
                "api/RestaurantTables/BulkUpdateTables", payload, cancellationToken);
            return await FinishAsync(result, "Đã lưu cấu hình tất cả bàn.", back);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TableUpdate(
            int id,
            int capacity,
            bool isActive,
            CancellationToken cancellationToken)
        {
            var back = Url.Action(nameof(Tables))!;

            if (id <= 0 || capacity < 1 || capacity > 12)
            {
                TempData["ManageError"] =
                    "Sức chứa phải từ 1 đến 12 người.";
                return LocalRedirect(back);
            }

            // UpdateTable cần đủ dữ liệu bàn: lấy bản hiện tại rồi chỉ đổi
            // hai trường được phép.
            var all = await CallApiAsync(
                HttpMethod.Get, "api/RestaurantTables/GetAllTables",
                null, cancellationToken);

            if (all == null)
            {
                TempData["ManageError"] = ApiUnavailableMessage;
                return LocalRedirect(back);
            }

            var failure = await HandleAuthFailureAsync(all);
            if (failure != null)
                return failure;

            var table = all.IsSuccess
                ? all.Read<List<ManageTableRow>>()?
                    .FirstOrDefault(t => t.Id == id)
                : null;

            if (table == null)
            {
                TempData["ManageError"] = "Không tìm thấy bàn.";
                return LocalRedirect(back);
            }

            var result = await CallApiAsync(
                HttpMethod.Put,
                $"api/RestaurantTables/UpdateTable/{id}",
                new
                {
                    table.Id,
                    table.TableName,
                    Capacity = capacity,
                    table.Status,
                    IsActive = isActive,
                    table.PositionX,
                    table.PositionY,
                    table.Shape,
                    table.DisplaySize
                },
                cancellationToken);

            return await FinishAsync(
                result, $"Đã cập nhật bàn {table.TableName}.", back);
        }

        // =====================================================
        // TIỆN ÍCH CHUNG
        // =====================================================
        private string SafeBack(string? returnUrl, string fallbackAction) =>
            !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : Url.Action(fallbackAction)!;

        // Xử lý kết quả chung: lỗi mạng, 401/403, thông báo từ API.
        private async Task<IActionResult> FinishAsync(
            ApiResult? result,
            string successMessage,
            string back)
        {
            if (result == null)
            {
                TempData["ManageError"] = ApiUnavailableMessage;
                return LocalRedirect(back);
            }

            var failure = await HandleAuthFailureAsync(result);
            if (failure != null)
                return failure;

            if (result.IsSuccess)
                TempData["ManageSuccess"] = successMessage;
            else
                TempData["ManageError"] =
                    result.Message ?? "Thao tác không thành công.";

            return LocalRedirect(back);
        }
    }
}
