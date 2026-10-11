namespace MVC_Restaurant.Services
{
    public class RestaurantApiService
    {
        private readonly HttpClient _httpClient;

        public RestaurantApiService(
            IHttpClientFactory httpClientFactory)
        {
            _httpClient = httpClientFactory
                .CreateClient("RestaurantAPI");
        }

        public async Task<bool> CheckConnectionAsync(
            CancellationToken cancellationToken = default)
        {
            using var response = await _httpClient.GetAsync(
                "swagger/index.html",
                cancellationToken);

            return response.IsSuccessStatusCode;
        }
    }
}