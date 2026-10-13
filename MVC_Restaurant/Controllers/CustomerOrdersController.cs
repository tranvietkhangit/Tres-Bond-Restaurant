using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models.Manage;
using MVC_Restaurant.Services;

namespace MVC_Restaurant.Controllers;

[Authorize(Roles = "Customer")]
public class CustomerOrdersController : Controller
{
    private readonly RestaurantApiService _api;
    private readonly IConfiguration _configuration;
    public CustomerOrdersController(RestaurantApiService api, IConfiguration configuration)
    { _api = api; _configuration = configuration; }
    private string? Image(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Uri.TryCreate(path, UriKind.Absolute, out var absolute))
            return absolute.Scheme is "https" or "http" ? path : null;
        var baseUrl = _configuration["ApiSettings:BaseUrl"]?.TrimEnd('/');
        return baseUrl == null ? null : $"{baseUrl}/{path.TrimStart('/')}";
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = new CustomerOrderViewModel();
        try
        {
            var sessions = await _api.SendAsync(HttpMethod.Get, "api/Orders/MyActiveSessions", cancellationToken: ct);
            if (!sessions.IsSuccess) { model.Error = "Không thể tải phiên dùng bữa. Vui lòng đăng nhập lại."; return View(model); }
            model.Sessions = sessions.Read<List<CustomerActiveSession>>() ?? new();
            if (model.Sessions.Count == 0) return View(model);
            model.SessionId = model.Sessions[0].Id;
            var menus = await _api.SendAsync(HttpMethod.Get, "api/Menus/GetAllMenus", cancellationToken: ct);
            if (!menus.IsSuccess) model.Error = "Không thể tải thực đơn.";
            else
            {
                model.Menus = (menus.Read<List<ManageMenuRow>>() ?? new()).Where(m => m.IsAvailable).ToList();
                foreach (var item in model.Menus) item.ImageUrl = Image(item.ImageUrl);
            }
            var orders = await _api.SendAsync(HttpMethod.Get, $"api/Orders/GetOrdersByDiningSession/{model.SessionId}", cancellationToken: ct);
            if (!orders.IsSuccess) model.Error = "Không thể tải các món đã gọi.";
            else model.Orders = orders.Read<List<ReceptionOrderRow>>() ?? new();
        }
        catch { model.Error = "Không kết nối được máy chủ. Vui lòng thử lại."; }
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PlaceOrder(int sessionId, int[] menuId, int[] quantity, CancellationToken ct)
    {
        if (sessionId <= 0 || menuId.Length == 0 || menuId.Length != quantity.Length || menuId.Length > 100 ||
            menuId.Any(x => x <= 0) || quantity.Any(x => x < 0 || x > 100))
        { TempData["OrderError"] = "Danh sách món không hợp lệ."; return RedirectToAction(nameof(Index)); }
        var items = menuId.Zip(quantity, (id, qty) => new { MenuId = id, Quantity = qty })
            .Where(x => x.Quantity > 0).ToArray();
        if (items.Length == 0) { TempData["OrderError"] = "Hãy chọn ít nhất một món."; return RedirectToAction(nameof(Index)); }
        try
        {
            // API validates that sessionId belongs to this customer and is Active.
            var result = await _api.SendAsync(HttpMethod.Post, "api/Orders/CreateOrder",
                new { DiningSessionId = sessionId, Items = items }, ct);
            TempData[result.IsSuccess ? "OrderSuccess" : "OrderError"] = result.IsSuccess
                ? "Đã gửi món thành công. Nhân viên sẽ tiếp nhận order." : "Không đặt được món. Kiểm tra phiên dùng bữa và thực đơn.";
        }
        catch { TempData["OrderError"] = "Không kết nối được máy chủ."; }
        return RedirectToAction(nameof(Index));
    }
}
