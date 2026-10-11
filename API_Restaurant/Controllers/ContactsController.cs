using API_Restaurant.Data;
using API_Restaurant.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ContactsController : ControllerBase
    {
        private readonly RestaurantDbContext _context;
        private readonly ILogger<ContactsController> _logger;

        private static readonly string[] AllowedStatuses =
        {
            "Chưa xử lý",
            "Đang xử lý",
            "Đã xử lý"
        };

        public ContactsController(
            RestaurantDbContext context,
            ILogger<ContactsController> logger)
        {
            _context = context;
            _logger = logger;
        }
        // GET: api/Contacts
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAllContacts()
        {
            var contacts = await _context.Contacts
                .AsNoTracking()
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => new
                {
                    c.Id,
                    c.FullName,
                    c.Email,
                    c.PhoneNumber,
                    c.Subject,
                    c.Message,
                    c.Status,
                    c.CreatedAt
                })
                .ToListAsync();

            return Ok(contacts);
        }

        // GET: api/Contacts/5
        [HttpGet("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetContactById(int id)
        {
            var contact = await _context.Contacts
                .AsNoTracking()
                .Where(c => c.Id == id)
                .Select(c => new
                {
                    c.Id,
                    c.FullName,
                    c.Email,
                    c.PhoneNumber,
                    c.Subject,
                    c.Message,
                    c.Status,
                    c.CreatedAt
                })
                .FirstOrDefaultAsync();

            if (contact == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy liên hệ."
                });
            }

            return Ok(contact);
        }

        // POST: api/Contacts
        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> CreateContact(
            [FromBody] CreateContactRequest request)
        {
            var contact = new Contact
            {
                FullName = request.FullName.Trim(),
                Email = request.Email.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber)
                    ? null
                    : request.PhoneNumber.Trim(),
                Subject = request.Subject.Trim(),
                Message = request.Message.Trim(),
                Status = "Chưa xử lý",
                CreatedAt = DateTime.UtcNow
            };

            _context.Contacts.Add(contact);
            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Contact {ContactId} was created",
                contact.Id);

            return CreatedAtAction(
                nameof(GetContactById),
                new { id = contact.Id },
                new
                {
                    message = "Gửi liên hệ thành công.",
                    contact.Id,
                    contact.Status,
                    contact.CreatedAt
                });
        }
        // PUT: api/Contacts/5/status
        [HttpPut("{id:int}/status")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateContactStatus(
            int id,
            [FromBody] UpdateContactStatusRequest request)
        {
            var contact = await _context.Contacts.FindAsync(id);

            if (contact == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy liên hệ."
                });
            }

            if (!AllowedStatuses.Contains(request.Status))
            {
                return BadRequest(new
                {
                    message = "Trạng thái không hợp lệ.",
                    allowedStatuses = AllowedStatuses
                });
            }

            contact.Status = request.Status;

            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Contact {ContactId} status changed to {Status}",
                contact.Id,
                contact.Status);

            return Ok(new
            {
                message = "Cập nhật trạng thái liên hệ thành công.",
                contact.Id,
                contact.Status
            });
        }

        // DELETE: api/Contacts/5
        [HttpDelete("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteContact(int id)
        {
            var contact = await _context.Contacts.FindAsync(id);

            if (contact == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy liên hệ."
                });
            }

            _context.Contacts.Remove(contact);
            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Contact {ContactId} was deleted",
                id);

            return Ok(new
            {
                message = "Xóa liên hệ thành công."
            });
        }
    }
    public class CreateContactRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
        [StringLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập email.")]
        [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [Phone(ErrorMessage = "Số điện thoại không hợp lệ.")]
        [StringLength(20)]
        public string? PhoneNumber { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập chủ đề.")]
        [StringLength(150)]
        public string Subject { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập nội dung.")]
        [StringLength(2000, MinimumLength = 10)]
        public string Message { get; set; } = string.Empty;
    }
    public class UpdateContactStatusRequest
    {
        [Required(ErrorMessage = "Vui lòng chọn trạng thái.")]
        public string Status { get; set; } = string.Empty;
    }
}