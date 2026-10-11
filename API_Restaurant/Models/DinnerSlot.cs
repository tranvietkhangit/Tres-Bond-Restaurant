using System.ComponentModel.DataAnnotations;

namespace API_Restaurant.Models
{
    public class DinnerSlot
    {
        public int Id { get; set; }

        [Required]
        [StringLength(50)]
        public string Name { get; set; } = string.Empty;

        public TimeSpan StartTime { get; set; }

        public TimeSpan EndTime { get; set; }

        [Range(1, 40)]
        public int Capacity { get; set; } = 40;

        public bool IsActive { get; set; } = true;

        public ICollection<Reservation> Reservations { get; set; }
            = new List<Reservation>();
    }
}