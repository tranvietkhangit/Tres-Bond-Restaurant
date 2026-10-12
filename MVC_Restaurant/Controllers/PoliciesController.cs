
using Microsoft.AspNetCore.Mvc;

namespace MVC_Restaurant.Controllers
{
    public class PoliciesController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Reservation()
        {
            return View();
        }

        public IActionResult Cancellation()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        public IActionResult Terms()
        {
            return View();
        }
    }
}
