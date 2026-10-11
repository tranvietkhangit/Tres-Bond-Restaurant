using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class RestaurantClosure
    {
        public int Id { get; set; }

        [Required]
        public DateOnly ClosureDate { get; set; }

        [StringLength(250)]
        public string? Reason { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
