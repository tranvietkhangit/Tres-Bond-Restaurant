using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class RestaurantTable
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Tên bàn không được để trống")]
        [StringLength(50,
            ErrorMessage = "Tên bàn không được vượt quá 50 ký tự")]
        public string TableName { get; set; } = string.Empty;

        [Range(1, 12,
            ErrorMessage = "Sức chứa phải từ 1 đến 12 người")]
        public int Capacity { get; set; }

        [Required(ErrorMessage = "Trạng thái bàn không được để trống")]
        [RegularExpression(
            "^(Available|Occupied|Reserved)$",
            ErrorMessage =
                "Trạng thái chỉ được là Available, Occupied hoặc Reserved")]
        public string Status { get; set; } = "Available";
        public bool IsActive { get; set; } = true;

        [Range(0, 100000000)]
        public decimal? DepositAmount { get; set; }

        [Range(0, 100)]
        public decimal PositionX { get; set; } = 50;

        [Range(0, 100)]
        public decimal PositionY { get; set; } = 50;

        [RegularExpression("^(Rectangle|Circle)$")]
        public string Shape { get; set; } = "Rectangle";

        [Range(40, 200)]
        public int DisplaySize { get; set; } = 80;
    }
}