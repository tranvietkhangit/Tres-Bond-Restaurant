
using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class MenusController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public MenusController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/Menus/GetAllMenus
        [HttpGet("GetAllMenus")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAllMenus()
        {
            var menus = await _context.Menus
                .AsNoTracking()
                .Include(m => m.Category)
                .OrderBy(m => m.Name)
                .ToListAsync();

            return Ok(menus);
        }

        // GET: api/Menus/GetMenuById/1
        [HttpGet("GetMenuById/{id:int}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetMenuById(int id)
        {
            var menu = await _context.Menus
                .AsNoTracking()
                .Include(m => m.Category)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (menu == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy món ăn hoặc đồ uống"
                });
            }

            return Ok(menu);
        }

        // POST: api/Menus/AddMenu
        [HttpPost("AddMenu")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AddMenu(Menu menu)
        {
            var categoryExists = await _context.Categories
                .AnyAsync(c => c.Id == menu.CategoryId);

            if (!categoryExists)
            {
                return BadRequest(new
                {
                    message = "Danh mục không tồn tại"
                });
            }

            _context.Menus.Add(menu);
            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetMenuById),
                new { id = menu.Id },
                menu);
        }

        // PUT: api/Menus/UpdateMenu/1
        [HttpPut("UpdateMenu/{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateMenu(
            int id, Menu updatedMenu)
        {
            if (id != updatedMenu.Id)
            {
                return BadRequest(new
                {
                    message = "ID trên URL không khớp với ID trong dữ liệu"
                });
            }

            var menu = await _context.Menus.FindAsync(id);

            if (menu == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy món ăn hoặc đồ uống"
                });
            }

            var categoryExists = await _context.Categories
                .AnyAsync(c => c.Id == updatedMenu.CategoryId);

            if (!categoryExists)
            {
                return BadRequest(new
                {
                    message = "Danh mục không tồn tại"
                });
            }

            menu.Name = updatedMenu.Name;
            menu.Description = updatedMenu.Description;
            menu.Price = updatedMenu.Price;
            menu.ImageUrl = updatedMenu.ImageUrl;
            menu.IsAvailable = updatedMenu.IsAvailable;
            menu.CategoryId = updatedMenu.CategoryId;

            await _context.SaveChangesAsync();

            return NoContent();
        }

        // DELETE: api/Menus/DeleteMenu/1
        [HttpDelete("DeleteMenu/{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteMenu(int id)
        {
            var menu = await _context.Menus.FindAsync(id);

            if (menu == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy món ăn hoặc đồ uống"
                });
            }
            bool hasOrderDetails = await _context.OrderDetails
    .AnyAsync(od => od.MenuId == id);

            if (hasOrderDetails)
            {
                return Conflict(new
                {
                    message = "Không thể xóa món ăn đã xuất hiện trong đơn hàng. Hãy ngừng phục vụ món ăn thay thế."
                });
            }
            _context.Menus.Remove(menu);
            await _context.SaveChangesAsync();

            return NoContent();
        }
    }
}
