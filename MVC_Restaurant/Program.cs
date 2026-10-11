using MVC_Restaurant.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient("RestaurantAPI", client =>
{
    var baseUrl = builder.Configuration["ApiSettings:BaseUrl"];

    if (string.IsNullOrWhiteSpace(baseUrl) ||
        !Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiUri) ||
        (apiUri.Scheme != Uri.UriSchemeHttp &&
         apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException(
            "ApiSettings:BaseUrl chưa được cấu hình hợp lệ.");
    }

    client.BaseAddress = apiUri;
    client.Timeout = TimeSpan.FromSeconds(30);
});

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<RestaurantApiService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
