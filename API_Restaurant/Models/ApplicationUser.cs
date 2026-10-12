using Microsoft.AspNetCore.Identity;

namespace API_Restaurant.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; } = string.Empty;

        public string? OtpHash { get; set; }

        public string? OtpPurpose { get; set; }

        public DateTime? OtpExpiresAtUtc { get; set; }

        public DateTime? OtpLastSentAtUtc { get; set; }

        public int OtpFailedAttempts { get; set; }

        public DateTime? OtpDailyCountDateUtc { get; set; }

        public int OtpDailySendCount { get; set; }
    }
}
