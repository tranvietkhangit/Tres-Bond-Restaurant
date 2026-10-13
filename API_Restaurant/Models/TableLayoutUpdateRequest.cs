using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class TableLayoutUpdateRequest
    {
        [Range(1, int.MaxValue)]
        public int TableId { get; set; }

        [Range(typeof(decimal), "0", "100")]
        public decimal PositionX { get; set; }

        [Range(typeof(decimal), "0", "100")]
        public decimal PositionY { get; set; }

        [RegularExpression("^(Rectangle|Circle)$")]
        public string Shape { get; set; } = "Rectangle";

        [Range(40, 200)]
        public int DisplaySize { get; set; } = 80;
    }
}