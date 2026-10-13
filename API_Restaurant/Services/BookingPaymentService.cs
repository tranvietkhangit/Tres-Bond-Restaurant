using PayOS;
using PayOS.Models.V2.PaymentRequests;
using PayOS.Models.Webhooks;

namespace API_Restaurant.Services
{
    public class BookingPaymentService
    {
        private readonly PayOSClient _payOS;

        public BookingPaymentService(PayOSClient payOS)
        {
            _payOS = payOS;
        }

        public async Task<dynamic> CreatePaymentLinkAsync(
            long orderCode,
            int amount,
            string description,
            string returnUrl,
            string cancelUrl)
        {
            var request = new CreatePaymentLinkRequest
            {
                OrderCode = orderCode,
                Amount = amount,
                Description = description,
                ReturnUrl = returnUrl,
                CancelUrl = cancelUrl
            };

            return await _payOS.PaymentRequests.CreateAsync(request);
        }

        public async Task<WebhookData> VerifyWebhookAsync(
            Webhook webhook)
        {
            return await _payOS.Webhooks.VerifyAsync(webhook);
        }
    }
}