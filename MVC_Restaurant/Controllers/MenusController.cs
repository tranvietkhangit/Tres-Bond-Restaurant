
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models;
using MVC_Restaurant.Models.Manage;

using MVC_Restaurant.Services;

namespace MVC_Restaurant.Controllers;

public class MenusController : Controller
{
    private readonly RestaurantApiService _api;

    public MenusController(RestaurantApiService api)
    {
        _api = api;
    }

    // Ảnh được lưu tại MVC_Restaurant/wwwroot/img/menu/
    // Không ghép đường dẫn với địa chỉ API.
    private string? Image(string? image)
    {
        if (string.IsNullOrWhiteSpace(image))
            return null;

        image = image.Trim().Replace("\\", "/");

        // Chuẩn hóa các đường dẫn cũ
        if (image.StartsWith("~/"))
            image = image.Substring(1);

        image = image.Replace(
            "/images/menu/",
            "/img/menu/",
            StringComparison.OrdinalIgnoreCase
        );

        // Nếu SQL lưu URL tuyệt đối cũ có đường dẫn /img/menu/,
        // chỉ lấy phần path để ảnh được phục vụ từ MVC.
        if (Uri.TryCreate(image, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme != Uri.UriSchemeHttp &&
                uri.Scheme != Uri.UriSchemeHttps)
                return null;

            image = uri.AbsolutePath;
        }

        if (!image.StartsWith("/"))
            image = "/" + image;

        return image;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try
        {
            var result = await _api.SendAsync(
                HttpMethod.Get,
                "api/Menus/GetAllMenus",
                cancellationToken: ct
            );

            if (!result.IsSuccess)
            {
                ViewBag.MenuError =
                    "Không tải được thực đơn từ hệ thống.";

                return View(new List<ManageMenuRow>());
            }

            var items =
                result.Read<List<ManageMenuRow>>() ?? new();

            foreach (var item in items)
            {
                item.ImageUrl = Image(item.ImageUrl);
            }

            return View(items);
        }
        catch
        {
            ViewBag.MenuError =
                "Không thể kết nối máy chủ thực đơn.";

            return View(new List<ManageMenuRow>());
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(
        int id,
        CancellationToken ct)
    {
        if (id <= 0)
            return NotFound();

        try
        {
            var result = await _api.SendAsync(
                HttpMethod.Get,
                $"api/Menus/GetMenuById/{id}",
                cancellationToken: ct
            );

            if (!result.IsSuccess)
                return NotFound();

            var menu = result.Read<ManageMenuRow>();

            if (menu == null)
                return NotFound();

            return View(new MenuDetailViewModel
            {
                Id = menu.Id,
                Name = menu.Name,
                Description = menu.Description ?? "",
                Price = menu.Price,
                ImageUrl = Image(menu.ImageUrl) ?? "",
                Category = menu.Category?.Name ?? "Thực đơn",
                IsAvailable = menu.IsAvailable
            });
        }
        catch
        {
            return StatusCode(
                503,
                "Máy chủ thực đơn tạm thời không khả dụng."
            );
        }
    }
}
