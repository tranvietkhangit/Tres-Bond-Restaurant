using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class MenusController : ControllerBase
    {
        private readonly RestaurantDbContext _context;
        private readonly IWebHostEnvironment _environment;

        private string MenuImageFolder =>
            Path.Combine(
                _environment.ContentRootPath,
                "Images",
                "Menus"
            );

        private const long MaxImageSize = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions =
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        public MenusController(
            RestaurantDbContext context,
            IWebHostEnvironment environment)
        {
            _context = context;
            _environment = environment;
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
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID món ăn không hợp lệ"
                });
            }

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
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> AddMenu(
            [FromForm] CreateMenuRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return BadRequest(new
                {
                    message = "Tên món ăn không được để trống"
                });
            }

            if (request.Price < 0)
            {
                return BadRequest(new
                {
                    message = "Giá món ăn không được âm"
                });
            }

            if (request.Description?.Length > 2000)
            {
                return BadRequest(new
                {
                    message = "Mô tả không được vượt quá 2000 ký tự"
                });
            }

            var categoryExists = await _context.Categories
                .AnyAsync(c => c.Id == request.CategoryId);

            if (!categoryExists)
            {
                return BadRequest(new
                {
                    message = "Danh mục không tồn tại"
                });
            }

            var imageError = ValidateImage(request.ImageFile);

            if (imageError != null)
            {
                return BadRequest(new { message = imageError });
            }

            string? imageUrl = null;

            try
            {
                if (request.ImageFile != null)
                {
                    imageUrl = await SaveImageAsync(request.ImageFile);
                }

                var menu = new Menu
                {
                    Name = request.Name.Trim(),
                    Description = request.Description,
                    Price = request.Price,
                    ImageUrl = imageUrl,
                    IsAvailable = request.IsAvailable,
                    CategoryId = request.CategoryId
                };

                _context.Menus.Add(menu);
                await _context.SaveChangesAsync();

                return CreatedAtAction(
                    nameof(GetMenuById),
                    new { id = menu.Id },
                    new
                    {
                        message = "Thêm món ăn thành công",
                        data = menu
                    });
            }
            catch
            {
                if (imageUrl != null)
                {
                    DeleteLocalImage(imageUrl);
                }

                throw;
            }
        }

        // PUT: api/Menus/UpdateMenu/1
        [HttpPut("UpdateMenu/{id:int}")]
        [Authorize(Roles = "Admin")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> UpdateMenu(
            int id,
            [FromForm] UpdateMenuRequest request)
        {
            if (id <= 0 || id != request.Id)
            {
                return BadRequest(new
                {
                    message = "ID trên URL không khớp với ID trong dữ liệu"
                });
            }

            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return BadRequest(new
                {
                    message = "Tên món ăn không được để trống"
                });
            }

            if (request.Price < 0)
            {
                return BadRequest(new
                {
                    message = "Giá món ăn không được âm"
                });
            }

            if (request.Description?.Length > 2000)
            {
                return BadRequest(new
                {
                    message = "Mô tả không được vượt quá 2000 ký tự"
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
                .AnyAsync(c => c.Id == request.CategoryId);

            if (!categoryExists)
            {
                return BadRequest(new
                {
                    message = "Danh mục không tồn tại"
                });
            }

            var imageError = ValidateImage(request.ImageFile);

            if (imageError != null)
            {
                return BadRequest(new { message = imageError });
            }

            var oldImageUrl = menu.ImageUrl;
            string? newImageUrl = null;

            try
            {
                if (request.ImageFile != null)
                {
                    newImageUrl = await SaveImageAsync(
                        request.ImageFile
                    );
                }

                menu.Name = request.Name.Trim();
                menu.Description = request.Description;
                menu.Price = request.Price;
                menu.IsAvailable = request.IsAvailable;
                menu.CategoryId = request.CategoryId;
                if (newImageUrl != null)
                {
                    menu.ImageUrl = newImageUrl;
                }

                await _context.SaveChangesAsync();
                if (newImageUrl != null &&
                    !string.IsNullOrWhiteSpace(oldImageUrl))
                {
                    DeleteLocalImage(oldImageUrl);
                }

                return Ok(new
                {
                    message = "Cập nhật món ăn thành công",
                    data = menu
                });
            }
            catch
            {
                if (newImageUrl != null)
                {
                    DeleteLocalImage(newImageUrl);
                }

                throw;
            }
        }

        // DELETE: api/Menus/DeleteMenu/1
        [HttpDelete("DeleteMenu/{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteMenu(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "ID món ăn không hợp lệ"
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

            bool hasOrderDetails = await _context.OrderDetails
                .AnyAsync(od => od.MenuId == id);

            if (hasOrderDetails)
            {
                return Conflict(new
                {
                    message = "Không thể xóa món ăn đã xuất hiện trong đơn hàng. Hãy ngừng phục vụ món ăn thay thế."
                });
            }

            var imageUrl = menu.ImageUrl;

            _context.Menus.Remove(menu);
            await _context.SaveChangesAsync();

            if (!string.IsNullOrWhiteSpace(imageUrl))
            {
                DeleteLocalImage(imageUrl);
            }

            return NoContent();
        }
        private static string? ValidateImage(IFormFile? imageFile)
        {
            if (imageFile == null)
            {
                return null;
            }

            if (imageFile.Length == 0)
            {
                return "File ảnh không được để trống";
            }

            if (imageFile.Length > MaxImageSize)
            {
                return "Dung lượng ảnh không được vượt quá 5 MB";
            }

            var extension = Path.GetExtension(imageFile.FileName)
                .ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
            {
                return "Chỉ chấp nhận ảnh JPG, JPEG, PNG hoặc WEBP";
            }

            return null;
        }
        private async Task<string> SaveImageAsync(IFormFile imageFile)
        {
            Directory.CreateDirectory(MenuImageFolder);

            var extension = Path.GetExtension(imageFile.FileName)
                .ToLowerInvariant();

            var fileName = $"{Guid.NewGuid():N}{extension}";
            var filePath = Path.Combine(MenuImageFolder, fileName);

            await using var stream = new FileStream(
                filePath,
                FileMode.CreateNew,
                FileAccess.Write
            );

            await imageFile.CopyToAsync(stream);

            return $"/images/menus/{fileName}";
        }
        private void DeleteLocalImage(string imageUrl)
        {
            const string urlPrefix = "/images/menus/";

            if (!imageUrl.StartsWith(
                    urlPrefix,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var fileName = imageUrl[urlPrefix.Length..];

            if (string.IsNullOrWhiteSpace(fileName) ||
                fileName != Path.GetFileName(fileName))
            {
                return;
            }

            var filePath = Path.Combine(MenuImageFolder, fileName);

            try
            {
                if (System.IO.File.Exists(filePath))
                {
                    System.IO.File.Delete(filePath);
                }
            }
            catch (IOException)
            {
        
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public class CreateMenuRequest
    {
        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public decimal Price { get; set; }

        public bool IsAvailable { get; set; } = true;

        public int CategoryId { get; set; }

        public IFormFile? ImageFile { get; set; }
    }

    public class UpdateMenuRequest : CreateMenuRequest
    {
        public int Id { get; set; }
    }
}
