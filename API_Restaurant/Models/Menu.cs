using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class Menu
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Tên món không được để trống")]
        [StringLength(150, ErrorMessage = "Tên món không được vượt quá 150 ký tự")]
        public string Name { get; set; } = string.Empty;

        [StringLength(1000, ErrorMessage = "Mô tả không được vượt quá 1000 ký tự")]
        public string Description { get; set; } = string.Empty;

        [Range(typeof(decimal), "0.01", "100000000", ErrorMessage = "Giá món phải lớn hơn 0")]
        public decimal Price { get; set; }

        public string? ImageUrl { get; set; }
        public bool IsAvailable { get; set; } = true;

        [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn danh mục")]
        public int CategoryId { get; set; }
        public Category? Category { get; set; }
    }
}
