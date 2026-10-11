namespace MVC_Restaurant.Models
{
    public class MenuDetailViewModel
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Category { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public string? ImageUrl { get; set; }

        public string? Ingredients { get; set; }

        public string? Allergens { get; set; }

        public bool IsAvailable { get; set; } = true;
    }
}