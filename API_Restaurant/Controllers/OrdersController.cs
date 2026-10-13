using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class OrdersController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public OrdersController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/Orders/GetOrderById/1
        [HttpGet("GetOrderById/{id:int}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetOrderById(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID đơn gọi món không hợp lệ"
                });
            }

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

            // Khách hàng chỉ được xem đơn của phiên dùng bữa của mình.
            if (User.IsInRole("Customer"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

                if (string.IsNullOrEmpty(userId) ||
                    order.DiningSession == null ||
                    order.DiningSession.UserId != userId)
                {
                    return Forbid();
                }
            }

            return Ok(new
            {
                order.Id,
                order.DiningSessionId,
                order.Status,
                order.CreatedAt,
                Items = order.OrderDetails.Select(d => new
                {
                    d.MenuId,
                    MenuName = d.Menu != null ? d.Menu.Name : null,
                    d.Quantity,
                    d.UnitPrice,
                    Subtotal = d.Quantity * d.UnitPrice
                }),
                TotalAmount = order.OrderDetails
                    .Sum(d => d.Quantity * d.UnitPrice)
            });
        }

        // GET: api/Orders/GetOrdersByDiningSession/1
        [HttpGet("GetOrdersByDiningSession/{diningSessionId:int}")]
        [Authorize(Roles = "Admin,Receptionist,Customer")]
        public async Task<IActionResult> GetOrdersByDiningSession(
            int diningSessionId)
        {
            if (diningSessionId <= 0)
            {
                return BadRequest(new
                {
                    message = "ID phiên dùng bữa không hợp lệ"
                });
            }

            var session = await _context.DiningSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == diningSessionId);

            if (session == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            if (User.IsInRole("Customer"))
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

                if (string.IsNullOrEmpty(userId) ||
                    session.UserId != userId)
                {
                    return Forbid();
                }
            }

            var orders = await _context.Orders
                .AsNoTracking()
                .Where(o => o.DiningSessionId == diningSessionId)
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
                        MenuName = d.Menu != null ? d.Menu.Name : null,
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

        // Customer: only expose their own ACTIVE dining sessions.
        [HttpGet("MyActiveSessions")]
        [Authorize(Roles = "Customer")]
        public async Task<IActionResult> MyActiveSessions()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
            var sessions = await _context.DiningSessions.AsNoTracking()
                .Where(s => s.UserId == userId && s.Status == "Active")
                .OrderByDescending(s => s.StartedAt)
                .Select(s => new {
                    s.Id,
                    s.RestaurantTableId,
                    TableName = s.RestaurantTable != null ? s.RestaurantTable.TableName : "",
                    s.StartedAt,
                    s.Status
                })
                .ToListAsync();
            return Ok(sessions);
        }

        // POST: api/Orders/CreateOrder
        [HttpPost("CreateOrder")]
        [Authorize(Roles = "Customer,Admin,Receptionist")]
        public async Task<IActionResult> CreateOrder(
            [FromBody] CreateOrderRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new
                {
                    message = "Không xác định được tài khoản đăng nhập"
                });
            }

            if (request.Items == null || request.Items.Count == 0)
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
            var session = await _context.DiningSessions
                .FirstOrDefaultAsync(
                    s => s.Id == request.DiningSessionId);

            if (session == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy phiên dùng bữa"
                });
            }

            if (User.IsInRole("Customer") && session.UserId != userId)
            {
                return Forbid();
            }

            if (session.Status != "Active")
            {
                return BadRequest(new
                {
                    message = "Chỉ được gọi món khi phiên dùng bữa đang hoạt động"
                });
            }
            if (request.Items.Any(i => i.Quantity < 1 || i.Quantity > 100))
            {
                return BadRequest(new
                {
                    message = "Số lượng mỗi món phải từ 1 đến 100"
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
                    order.DiningSessionId,
                    order.Status,
                    order.CreatedAt,
                    Items = order.OrderDetails.Select(d => new
                    {
                        d.MenuId,
                        MenuName = menus.First(m => m.Id == d.MenuId).Name,
                        d.Quantity,
                        d.UnitPrice,
                        Subtotal = d.Quantity * d.UnitPrice
                    }),
                    TotalAmount = order.OrderDetails
                        .Sum(d => d.Quantity * d.UnitPrice)
                });
        }

        // PUT: api/Orders/UpdateOrderStatus/1
        [HttpPut("UpdateOrderStatus/{id:int}")]
        [Authorize(Roles = "Admin,Receptionist")]
        public async Task<IActionResult> UpdateOrderStatus(
            int id,
            [FromBody] string? newStatus)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID đơn gọi món không hợp lệ"
                });
            }

            if (string.IsNullOrWhiteSpace(newStatus))
            {
                return BadRequest(new
                {
                    message = "Vui lòng cung cấp trạng thái mới"
                });
            }

            newStatus = newStatus.Trim();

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
                    message = $"Không thể chuyển trạng thái đơn gọi món từ {order.Status} sang {newStatus}"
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