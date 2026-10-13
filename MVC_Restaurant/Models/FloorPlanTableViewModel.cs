namespace MVC_Restaurant.Models.Booking
{
    public class FloorPlanTableViewModel
    {
        public int Id { get; set; }

        public string TableName { get; set; } = string.Empty;

        public int Capacity { get; set; }

        public decimal PositionX { get; set; } = 50;

        public decimal PositionY { get; set; } = 50;

        public string Shape { get; set; } = "Rectangle";

        public int DisplaySize { get; set; } = 80;

        public string Availability { get; set; } = "Unknown";
    }
}