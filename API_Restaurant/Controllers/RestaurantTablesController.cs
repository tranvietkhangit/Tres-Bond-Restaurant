
using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class RestaurantTablesController : ControllerBase
    {
        private readonly RestaurantDbContext _context;

        public RestaurantTablesController(RestaurantDbContext context)
        {
            _context = context;
        }

        // GET: api/RestaurantTables/GetAllTables
        [HttpGet("GetAllTables")]
        public async Task<IActionResult> GetAllTables()
        {
            var tables = await _context.RestaurantTables
                .AsNoTracking()
                .OrderBy(t => t.TableName)
                .ToListAsync();

            return Ok(tables);
        }

        // GET: api/RestaurantTables/GetTableById/1
        [HttpGet("GetTableById/{id:int}")]
        public async Task<IActionResult> GetTableById(int id)
        {
            var table = await _context.RestaurantTables
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == id);

            if (table == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy bàn ăn"
                });
            }
            return Ok(table);
        }
        // POST: api/RestaurantTables/AddTable
        [HttpPost("AddTable")]
        public async Task<IActionResult> AddTable(
            RestaurantTable table)
        {
            // Kiểm tra tên bàn đã tồn tại chưa
            bool nameExists = await _context.RestaurantTables
                .AnyAsync(t => t.TableName == table.TableName);
            if (nameExists)
            {
                return Conflict(new
                {
                    message = "Tên bàn đã tồn tại"
                });
            }
            _context.RestaurantTables.Add(table);
            await _context.SaveChangesAsync();
            return CreatedAtAction(
                nameof(GetTableById),
                new { id = table.Id },
                table);
        }
        // PUT: api/RestaurantTables/UpdateTable/1
        [HttpPut("UpdateTable/{id:int}")]
        public async Task<IActionResult> UpdateTable(
            int id,
            RestaurantTable updatedTable)
        {
            if (id != updatedTable.Id)
            {
                return BadRequest(new
                {
                    message = "ID trên URL không khớp với ID trong dữ liệu"
                });
            }
            var table = await _context.RestaurantTables
                .FindAsync(id);

            if (table == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy bàn ăn"
                });
            }
            // Kiểm tra tên bàn trùng với bàn khác
            bool nameExists = await _context.RestaurantTables
                .AnyAsync(t =>
                    t.TableName == updatedTable.TableName &&
                    t.Id != id);

            if (nameExists)
            {
                return Conflict(new
                {
                    message = "Tên bàn đã được sử dụng bởi bàn khác"
                });
            }
            table.TableName = updatedTable.TableName;
            table.Capacity = updatedTable.Capacity;
            table.Status = updatedTable.Status;
            await _context.SaveChangesAsync();
            return NoContent();
        }
        // DELETE: api/RestaurantTables/DeleteTable/1
        [HttpDelete("DeleteTable/{id:int}")]
        public async Task<IActionResult> DeleteTable(int id)
        {
            var table = await _context.RestaurantTables
                .FindAsync(id);

            if (table == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy bàn ăn"
                });
            }
            _context.RestaurantTables.Remove(table);
            await _context.SaveChangesAsync();
            return NoContent();
        }
    }
}
