using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class Category
    {
        public int Id { get; set; }
        [Required(ErrorMessage = "Tên danh mục không được để trống")]
        [StringLength(100, ErrorMessage = "Tên danh mục không được vượt quá 100 ký tự")]
        public string Name { get; set; } = string.Empty;
        [Required(ErrorMessage = "Loại danh mục không được để trống")]
        [RegularExpression("^(Food|Drink)$", ErrorMessage = "Loại danh mục chỉ được là Food hoặc Drink")]
        public string Type { get; set; } = string.Empty;

    }
}
