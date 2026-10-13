using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Services;

namespace MVC_Restaurant.Controllers
{
    // Lớp cơ sở cho các controller gọi API có xác thực.
    // Xử lý thống nhất: lỗi mạng, token hết hạn (401), không đủ quyền (403).
    public abstract class ApiControllerBase : Controller
    {
        protected readonly RestaurantApiService Api;

        protected ApiControllerBase(RestaurantApiService api)
        {
            Api = api;
        }

        // Trả null nếu không gọi được API (đã thông báo bằng message dễ hiểu).
        protected async Task<ApiResult?> CallApiAsync(
            HttpMethod method,
            string url,
            object? body,
            CancellationToken cancellationToken)
        {
            try
            {
                return await Api.SendAsync(
                    method, url, body, cancellationToken);
            }
            catch (HttpRequestException)
            {
                return null;
            }
            catch (TaskCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }
        }

        // Như CallApiAsync nhưng gửi HttpContent (multipart upload ảnh).
        protected async Task<ApiResult?> CallApiContentAsync(
            HttpMethod method,
            string url,
            HttpContent content,
            CancellationToken cancellationToken)
        {
            try
            {
                return await Api.SendContentAsync(
                    method, url, content, cancellationToken);
            }
            catch (HttpRequestException)
            {
                return null;
            }
            catch (TaskCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }
        }

        // 401: token hết hạn/không hợp lệ -> đăng xuất và yêu cầu đăng nhập lại.
        // 403: không đủ quyền -> trang AccessDenied.
        // Trả null nếu kết quả không phải lỗi xác thực/phân quyền.
        protected async Task<IActionResult?> HandleAuthFailureAsync(
            ApiResult result)
        {
            if (result.IsUnauthorized)
            {
                await HttpContext.SignOutAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme);

                TempData["AccountError"] =
                    "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";

                var returnUrl = Request.Method == HttpMethods.Get
                    ? $"{Request.Path}{Request.QueryString}"
                    : null;

                return RedirectToAction(
                    "Login", "Account", new { returnUrl });
            }

            if (result.IsForbidden)
            {
                return RedirectToAction("AccessDenied", "Account");
            }

            return null;
        }

        protected const string ApiUnavailableMessage =
            "Không thể kết nối đến máy chủ nhà hàng. Vui lòng thử lại sau.";
    }
}
