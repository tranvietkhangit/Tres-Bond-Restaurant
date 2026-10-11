using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OrdersController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public OrdersController(RestaurantDbContext context)
        {
            _context = context;
        }
        // GET: api/Orders/GetOrderById/1
        [HttpGet("GetOrderById/{id}")]
        public async Task<IActionResult> GetOrderById(int id)
        {
            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.DiningSession)
                .Include(o => o.OrderDetails)
                    .ThenInclude(d => d.Menu)
                .FirstOrDefaultAsync(o => o.Id == id);

            if (order == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy đơn gọi món"
                });
            }

            return Ok(new
            {
                order.Id,
                order.DiningSessionId,
                order.Status,
                order.CreatedAt,
                items = order.OrderDetails.Select(d => new
                {
                    d.MenuId,
                    MenuName = d.Menu != null ? d.Menu.Name : null,
                    d.Quantity,
                    d.UnitPrice,
                    Subtotal = d.Quantity * d.UnitPrice
                })
            });
        }
        // GET: api/Orders/GetOrdersByDiningSession/1
        [HttpGet("GetOrdersByDiningSession/{diningSessionId}")]
        public async Task<IActionResult> GetOrdersByDiningSession(
            int diningSessionId)
        {
            var sessionExists = await _context.DiningSessions
                .AnyAsync(s => s.Id == diningSessionId);

            if (!sessionExists)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            var orders = await _context.Orders
                .AsNoTracking()
                .Where(o => o.DiningSessionId == diningSessionId)
                .Include(o => o.OrderDetails)
                    .ThenInclude(d => d.Menu)
                .OrderBy(o => o.CreatedAt)
                .Select(o => new
                {
                    o.Id,
                    o.DiningSessionId,
                    o.Status,
                    o.CreatedAt,

                    Items = o.OrderDetails.Select(d => new
                    {
                        d.MenuId,
                        MenuName = d.Menu != null
                            ? d.Menu.Name
                            : null,
                        d.Quantity,
                        d.UnitPrice,
                        Subtotal = d.Quantity * d.UnitPrice
                    }),

                    TotalAmount = o.OrderDetails
                        .Sum(d => d.Quantity * d.UnitPrice)
                })
                .ToListAsync();

            return Ok(orders);
        }
        // PUT: api/Orders/UpdateOrderStatus/1
        [HttpPut("UpdateOrderStatus/{id}")]
        public async Task<IActionResult> UpdateOrderStatus(
            int id,
            [FromBody] string newStatus)
        {
            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == id);

            if (order == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy đơn gọi món"
                });
            }

            var allowedTransitions = new Dictionary<string, string[]>
    {
        { "Pending", new[] { "Preparing", "Cancelled" } },
        { "Preparing", new[] { "Served", "Cancelled" } }
    };

            if (!allowedTransitions.TryGetValue(
                    order.Status, out var allowedStatuses) ||
                !allowedStatuses.Contains(newStatus))
            {
                return BadRequest(new
                {
                    message = "Không thể chuyển trạng thái đơn gọi món từ "
                        + order.Status + " sang " + newStatus
                });
            }

            order.Status = newStatus;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Cập nhật trạng thái đơn gọi món thành công",
                orderId = order.Id,
                status = order.Status
            });
        }
        // POST: api/Orders/CreateOrder
        [HttpPost("CreateOrder")]
        public async Task<IActionResult> CreateOrder(
            [FromBody] CreateOrderRequest request)
        {
            var session = await _context.DiningSessions
                .FirstOrDefaultAsync(s => s.Id == request.DiningSessionId);

            if (session == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            if (session.Status != "Active")
            {
                return BadRequest(new
                {
                    message = "Chỉ được gọi món khi phiên dùng bữa đang hoạt động"
                });
            }

            if (request.Items == null || !request.Items.Any())
            {
                return BadRequest(new
                {
                    message = "Đơn gọi món phải có ít nhất một món"
                });
            }

            var menuIds = request.Items
                .Select(i => i.MenuId)
                .ToList();

            if (menuIds.Distinct().Count() != menuIds.Count)
            {
                return BadRequest(new
                {
                    message = "Không được thêm trùng món trong cùng một yêu cầu"
                });
            }

            var menus = await _context.Menus
                .Where(m => menuIds.Contains(m.Id))
                .ToListAsync();

            if (menus.Count != menuIds.Count)
            {
                return BadRequest(new
                {
                    message = "Có món ăn không tồn tại"
                });
            }

            var unavailableMenu = menus.FirstOrDefault(m => !m.IsAvailable);

            if (unavailableMenu != null)
            {
                return BadRequest(new
                {
                    message = $"Món '{unavailableMenu.Name}' hiện không phục vụ"
                });
            }

            foreach (var item in request.Items)
            {
                if (item.Quantity < 1 || item.Quantity > 100)
                {
                    return BadRequest(new
                    {
                        message = "Số lượng mỗi món phải từ 1 đến 100"
                    });
                }
            }

            var order = new Order
            {
                DiningSessionId = session.Id,
                CreatedAt = DateTime.UtcNow,
                Status = "Pending",
                OrderDetails = request.Items.Select(item =>
                {
                    var menu = menus.First(m => m.Id == item.MenuId);

                    return new OrderDetail
                    {
                        MenuId = menu.Id,
                        Quantity = item.Quantity,
                        UnitPrice = menu.Price
                    };
                }).ToList()
            };

            _context.Orders.Add(order);
            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetOrderById),
                new { id = order.Id },
                new
                {
                    message = "Tạo đơn gọi món thành công",
                    orderId = order.Id,
                    diningSessionId = order.DiningSessionId,
                    order.Status,
                    order.CreatedAt,
                    items = order.OrderDetails.Select(d => new
                    {
                        d.MenuId,
                        MenuName = menus.First(m => m.Id == d.MenuId).Name,
                        d.Quantity,
                        d.UnitPrice,
                        Subtotal = d.Quantity * d.UnitPrice
                    })
                });
        }
    }

    public class CreateOrderRequest
    {
        [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
        public int DiningSessionId { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.MinLength(1)]
        public List<CreateOrderItemRequest> Items { get; set; } = new();
    }

    public class CreateOrderItemRequest
    {
        [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
        public int MenuId { get; set; }

        [System.ComponentModel.DataAnnotations.Range(1, 100)]
        public int Quantity { get; set; }
    }
}