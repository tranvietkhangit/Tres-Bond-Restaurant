namespace API_Restaurant.Models
{
    public class BookingPaymentResponse
    {
        public int ReservationId { get; set; }

        public int PaymentTransactionId { get; set; }

        public decimal DepositAmount { get; set; }

        public string CheckoutUrl { get; set; } = string.Empty;

        public string? QrCode { get; set; }

        public DateTime ExpiresAt { get; set; }

        public string Status { get; set; } = "Pending";
    }
}