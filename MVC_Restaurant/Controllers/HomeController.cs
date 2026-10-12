
using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models;
using MVC_Restaurant.Services;
using System.Diagnostics;

namespace MVC_Restaurant.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly RestaurantApiService _restaurantApiService;

        public HomeController(
            ILogger<HomeController> logger,
            RestaurantApiService restaurantApiService)
        {
            _logger = logger;
            _restaurantApiService = restaurantApiService;
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult About()
        {
            return View();
        }

        [HttpGet]
        public IActionResult Contact()
        {
            return View(new ContactViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Contact(
            ContactViewModel model,
            CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                var sent = await _restaurantApiService.SendContactAsync(
                    model,
                    cancellationToken);

                if (sent)
                {
                    TempData["ContactSuccess"] =
                        "Cảm ơn bạn đã liên hệ TRÈS BOND. " +
                        "Chúng tôi đã nhận được lời nhắn của bạn.";

                    return RedirectToAction(nameof(Contact));
                }

                ModelState.AddModelError(
                    string.Empty,
                    "Chưa thể gửi liên hệ. Vui lòng thử lại sau.");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "Không thể kết nối API khi gửi liên hệ.");

                ModelState.AddModelError(
                    string.Empty,
                    "Hệ thống đang gặp sự cố kết nối. Vui lòng thử lại sau.");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Yêu cầu gửi liên hệ đã hết thời gian chờ.");

                ModelState.AddModelError(
                    string.Empty,
                    "Hệ thống phản hồi chậm. Vui lòng thử lại sau.");
            }

            return View(model);
        }

        [ResponseCache(
            Duration = 0,
            Location = ResponseCacheLocation.None,
            NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel
            {
                RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
            });
        }
    }
}
