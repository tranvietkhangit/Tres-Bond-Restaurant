using MVC_Restaurant.Models.Manage;

namespace MVC_Restaurant.Services;

/// <summary>Ẩn nút gọi món nếu Customer không có phiên đang phục vụ. Fail closed.</summary>
public sealed class CustomerDiningVisibilityService
{
    private readonly RestaurantApiService _api;
    private readonly IHttpContextAccessor _accessor;
    private const string CacheKey = "TrèsBond.CustomerHasActiveDiningSession";

    public CustomerDiningVisibilityService(RestaurantApiService api, IHttpContextAccessor accessor)
    {
        _api = api;
        _accessor = accessor;
    }

    public async Task<bool> CanOrderAsync()
    {
        var context = _accessor.HttpContext;
        if (context?.User?.Identity?.IsAuthenticated != true ||
            !context.User.IsInRole("Customer")) return false;
        if (context.Items.TryGetValue(CacheKey, out var cached) && cached is bool value)
            return value;
        bool allowed = false;
        try
        {
            // Navbar không được giữ trang thanh toán chỉ vì API kiểm tra nút gọi món chậm.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(650));
            var response = await _api.SendAsync(HttpMethod.Get, "api/Orders/MyActiveSessions",
                cancellationToken: timeout.Token);
            allowed = response.IsSuccess &&
                (response.Read<List<CustomerActiveSession>>()?.Count > 0);
        }
        catch (Exception)
        {
            // API lỗi hoặc JWT hết hạn: không hiển thị nút.
        }
        context.Items[CacheKey] = allowed;
        return allowed;
    }
}
