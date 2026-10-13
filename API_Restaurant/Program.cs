using System.Text;
using PayOS;
using API_Restaurant.Data;
using API_Restaurant.Middlewares;
using API_Restaurant.Models;
using API_Restaurant.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var logDirectory = Path.Combine(
    Directory.GetCurrentDirectory(),
    "Logs");

Directory.CreateDirectory(logDirectory);

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override(
        "Microsoft.AspNetCore",
        Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(
        Path.Combine(logDirectory, "log-.txt"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate:
            "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog();

    builder.Services.AddDbContext<RestaurantDbContext>(options =>
        options.UseSqlServer(
            builder.Configuration.GetConnectionString(
                "RestaurantManagementDB")));

    builder.Services.AddDataProtection();

    // Email SMTP service
    builder.Services.AddTransient<EmailService>();
    builder.Services.AddTransient<InvoiceReceiptService>();
    // PayOS configuration
    var payOsClientId = builder.Configuration["PayOS:ClientId"];
    var payOsApiKey = builder.Configuration["PayOS:ApiKey"];
    var payOsChecksumKey = builder.Configuration["PayOS:ChecksumKey"];

    if (string.IsNullOrWhiteSpace(payOsClientId) ||
        string.IsNullOrWhiteSpace(payOsApiKey) ||
        string.IsNullOrWhiteSpace(payOsChecksumKey))
    {
        throw new InvalidOperationException(
            "Thiếu cấu hình PayOS trong User Secrets.");
    }

    builder.Services.AddSingleton(_ =>
        new PayOSClient(
            payOsClientId,
            payOsApiKey,
            payOsChecksumKey));
    builder.Services.AddScoped<BookingPaymentService>();
    // JWT
    var jwtSettings = builder.Configuration.GetSection("Jwt");

    var secretKey = jwtSettings["SecretKey"]
        ?? throw new InvalidOperationException(
            "Chưa cấu hình Jwt:SecretKey.");

    var key = Encoding.UTF8.GetBytes(secretKey);

    builder.Services
        .AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme =
                JwtBearerDefaults.AuthenticationScheme;

            options.DefaultChallengeScheme =
                JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters =
                new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings["Issuer"],

                    ValidateAudience = true,
                    ValidAudience = jwtSettings["Audience"],

                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey =
                        new SymmetricSecurityKey(key),

                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };
        });

    // Identity
    builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.SignIn.RequireConfirmedEmail = true;

        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(5);
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<RestaurantDbContext>()
    .AddDefaultTokenProviders();

    builder.Services.AddControllers();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddHostedService<BookingExpirationService>();
    builder.Services.AddSwaggerGen(options =>
    {
        options.AddSecurityDefinition("Bearer",
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = Microsoft.OpenApi.Models.ParameterLocation.Header,
                Description =
                    "Nhập JWT Token. Ví dụ: Bearer eyJhbGciOi..."
            });

        options.AddSecurityRequirement(
            new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
            {
                {
                    new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                    {
                        Reference =
                            new Microsoft.OpenApi.Models.OpenApiReference
                            {
                                Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                                Id = "Bearer"
                            }
                    },
                    Array.Empty<string>()
                }
            });
    });

    var app = builder.Build();

    // Chỉ đăng ký middleware ghi log một lần.
    app.UseMiddleware<RequestLoggingMiddleware>();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseHttpsRedirection();

    var imagePath = Path.Combine(
        app.Environment.ContentRootPath,
        "Images");

    Directory.CreateDirectory(imagePath);

    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(imagePath),
        RequestPath = "/images"
    });

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    // Seed roles và tài khoản Admin trong Development.
    using (var scope = app.Services.CreateScope())
    {
        var services = scope.ServiceProvider;

        var roleManager =
            services.GetRequiredService<RoleManager<IdentityRole>>();

        var userManager =
            services.GetRequiredService<UserManager<ApplicationUser>>();

        string[] roles =
        {
            "Admin",
            "Receptionist",
            "Customer"
        };

        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(
                    new IdentityRole(role));

                if (!result.Succeeded)
                {
                    var errors = string.Join(
                        "; ",
                        result.Errors.Select(e => e.Description));

                    throw new InvalidOperationException(
                        $"Không thể tạo Role {role}: {errors}");
                }
            }
        }

        if (app.Environment.IsDevelopment())
        {
            var adminEmail =
                app.Configuration["AdminSeed:Email"];

            var adminPassword =
                app.Configuration["AdminSeed:Password"];

            var adminFullName =
                app.Configuration["AdminSeed:FullName"];

            if (string.IsNullOrWhiteSpace(adminEmail) ||
                string.IsNullOrWhiteSpace(adminPassword) ||
                string.IsNullOrWhiteSpace(adminFullName))
            {
                throw new InvalidOperationException(
                    "Thiếu cấu hình AdminSeed trong User Secrets.");
            }

            var admin = await userManager.FindByEmailAsync(
                adminEmail);

            if (admin == null)
            {
                admin = new ApplicationUser
                {
                    UserName = adminEmail,
                    Email = adminEmail,
                    FullName = adminFullName,
                    EmailConfirmed = true
                };

                var createResult = await userManager.CreateAsync(
                    admin,
                    adminPassword);

                if (!createResult.Succeeded)
                {
                    var errors = string.Join(
                        "; ",
                        createResult.Errors.Select(e => e.Description));

                    throw new InvalidOperationException(
                        $"Không thể tạo tài khoản Admin: {errors}");
                }

                var roleResult = await userManager.AddToRoleAsync(
                    admin,
                    "Admin");

                if (!roleResult.Succeeded)
                {
                    await userManager.DeleteAsync(admin);

                    var errors = string.Join(
                        "; ",
                        roleResult.Errors.Select(e => e.Description));

                    throw new InvalidOperationException(
                        $"Không thể gán Role Admin: {errors}");
                }
            }
            else
            {
                var adminRoles =
                    await userManager.GetRolesAsync(admin);

                if (!adminRoles.Contains("Admin"))
                {
                    throw new InvalidOperationException(
                        "Email AdminSeed đã thuộc về tài khoản " +
                        "không có Role Admin. Hãy kiểm tra database.");
                }
            }
        }
    }

    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "API_Restaurant terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
