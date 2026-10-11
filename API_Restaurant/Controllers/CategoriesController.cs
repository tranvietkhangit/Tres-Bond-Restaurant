using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CategoriesController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public CategoriesController(RestaurantDbContext context)
        {
            _context = context;
        }
        // GET: api/Categories/GetAllCategories
        [HttpGet("GetAllCategories")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAllCategories()
        {
            var categories = await _context.Categories
                .AsNoTracking()
                .OrderBy(c => c.Name)
                .ToListAsync();

            return Ok(categories);
        }
        // GET: api/Categories/GetCategoryById/5
        [HttpGet("GetCategoryById/{id:int}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetCategoryById(int id)
        {
            var category = await _context.Categories
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == id);

            if (category == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy danh mục"
                });
            }

            return Ok(category);
        }
        [HttpPost("AddCategory")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AddCategory(Category category)
        {
            category.Name = category.Name.Trim();

            bool nameExists = await _context.Categories
                .AnyAsync(c => c.Name == category.Name);

            if (nameExists)
            {
                return Conflict(new
                {
                    message = "Tên danh mục đã tồn tại"
                });
            }

            _context.Categories.Add(category);
            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetCategoryById),
                new { id = category.Id },
                category);
        }
        // PUT: api/Categories/UpdateCategory/5
        [HttpPut("UpdateCategory/{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateCategory(
            int id, Category updatedCategory)
        {
            if (id != updatedCategory.Id)
            {
                return BadRequest(new
                {
                    message = "ID trên URL không khớp với ID trong dữ liệu"
                });
            }

            var category = await _context.Categories.FindAsync(id);

            if (category == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy danh mục"
                });
            }
            updatedCategory.Name = updatedCategory.Name.Trim();

            bool nameExists = await _context.Categories
                .AnyAsync(c =>
                    c.Id != id &&
                    c.Name == updatedCategory.Name);

            if (nameExists)
            {
                return Conflict(new
                {
                    message = "Tên danh mục đã được sử dụng"
                });
            }

            category.Name = updatedCategory.Name;
            category.Type = updatedCategory.Type;

            await _context.SaveChangesAsync();
            return NoContent();
        }
        // DELETE: api/Categories/DeleteCategory/5
        [HttpDelete("DeleteCategory/{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var category = await _context.Categories.FindAsync(id);

            if (category == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy danh mục"
                });
            }

            bool hasMenus = await _context.Menus
                .AnyAsync(m => m.CategoryId == id);

            if (hasMenus)
            {
                return Conflict(new
                {
                    message = "Không thể xóa danh mục đang có món ăn"
                });
            }

            _context.Categories.Remove(category);
            await _context.SaveChangesAsync();

            return NoContent();
        }
    }
}
