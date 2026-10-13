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

        public bool IsActive { get; set; } = true;

        public ICollection<Reservation> Reservations { get; set; }
            = new List<Reservation>();
    }
}