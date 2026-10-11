using Microsoft.AspNetCore.Mvc;

namespace API_Restaurant.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class HealthController : ControllerBase
    {
        [HttpGet]
        public IActionResult Get()
        {
            return Ok(new
            {
                status = "OK",
                message = "TRÈS BON API đang hoạt động!",
                timestamp = DateTimeOffset.Now
            });
        }
    }
}
