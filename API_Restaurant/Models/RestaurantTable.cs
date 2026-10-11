namespace API_Restaurant.Models
{
    public class RestaurantTable
    {
        public int Id { get; set; }

        public string TableName { get; set; } = string.Empty;

        public int Capacity { get; set; }

        public string Status { get; set; } = "Available";
    }
}
