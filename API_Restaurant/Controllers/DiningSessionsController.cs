
using API_Restaurant.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin,Receptionist")]
    public class DiningSessionsController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public DiningSessionsController(
            RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/DiningSessions/GetAllDiningSessions
        [HttpGet("GetAllDiningSessions")]
        public async Task<IActionResult> GetAllDiningSessions()
        {
            var sessions = await _context.DiningSessions
                .AsNoTracking()
                .OrderByDescending(s => s.StartedAt)
                .Select(s => new
                {
                    s.Id,
                    s.ReservationId,
                    s.UserId,

                    CustomerName = s.User != null
                        ? s.User.FullName
                        : null,

                    s.RestaurantTableId,

                    TableName = s.RestaurantTable != null
                        ? s.RestaurantTable.TableName
                        : null,

                    s.StartedAt,
                    s.EndedAt,
                    s.Status
                })
                .ToListAsync();

            return Ok(new
            {
                message = "Lấy danh sách phiên dùng bữa thành công",
                data = sessions
            });
        }

        // GET: api/DiningSessions/GetDiningSessionById/1
        [HttpGet("GetDiningSessionById/{id:int}")]
        public async Task<IActionResult> GetDiningSessionById(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID phiên dùng bữa không hợp lệ"
                });
            }

            var session = await _context.DiningSessions
                .AsNoTracking()
                .Where(s => s.Id == id)
                .Select(s => new
                {
                    s.Id,
                    s.ReservationId,
                    s.UserId,

                    CustomerName = s.User != null
                        ? s.User.FullName
                        : null,

                    CustomerEmail = s.User != null
                        ? s.User.Email
                        : null,

                    s.RestaurantTableId,

                    TableName = s.RestaurantTable != null
                        ? s.RestaurantTable.TableName
                        : null,

                    s.StartedAt,
                    s.EndedAt,
                    s.Status
                })
                .FirstOrDefaultAsync();

            if (session == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            return Ok(session);
        }
    }
}
