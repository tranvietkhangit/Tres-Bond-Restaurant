using API_Restaurant.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace API_Restaurant.Data
{
    public class RestaurantDbContext
        : IdentityDbContext<ApplicationUser>
    {
        public RestaurantDbContext(
            DbContextOptions<RestaurantDbContext> options)
            : base(options)
        {
        }

        public DbSet<RestaurantTable> RestaurantTables { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Menu> Menus { get; set; }
        public DbSet<Reservation> Reservations { get; set; }
        public DbSet<DinnerSlot> DinnerSlots { get; set; }
        public DbSet<DiningSession> DiningSessions { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderDetail> OrderDetails { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<InvoiceDetail> InvoiceDetails { get; set; }
        public DbSet<PaymentTransaction> PaymentTransactions { get; set; }
        public DbSet<RestaurantClosure> RestaurantClosures { get; set; }
        public DbSet<Contact> Contacts { get; set; }
        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // InvoiceDetail -> Invoice
            builder.Entity<InvoiceDetail>()
                .HasOne(d => d.Invoice)
                .WithMany(i => i.InvoiceDetails)
                .HasForeignKey(d => d.InvoiceId)
                .OnDelete(DeleteBehavior.NoAction);

            // InvoiceDetail -> OrderDetail
            builder.Entity<InvoiceDetail>()
                .HasOne(d => d.OrderDetail)
                .WithMany()
                .HasForeignKey(d => d.OrderDetailId)
                .OnDelete(DeleteBehavior.NoAction);

            // Reservation -> DinnerSlot
            builder.Entity<Reservation>()
                .HasOne(r => r.DinnerSlot)
                .WithMany(s => s.Reservations)
                .HasForeignKey(r => r.DinnerSlotId)
                .OnDelete(DeleteBehavior.Restrict);

            // Seed ba lượt phục vụ cố định
            builder.Entity<DinnerSlot>().HasData(
                new DinnerSlot
                {
                    Id = 1,
                    Name = "Early Dinner",
                    StartTime = new TimeSpan(17, 30, 0),
                    EndTime = new TimeSpan(19, 0, 0),
                    Capacity = 40,
                    IsActive = true
                },
                new DinnerSlot
                {
                    Id = 2,
                    Name = "Main Dinner",
                    StartTime = new TimeSpan(19, 0, 0),
                    EndTime = new TimeSpan(20, 30, 0),
                    Capacity = 40,
                    IsActive = true
                },
                new DinnerSlot
                {
                    Id = 3,
                    Name = "Late Dinner",
                    StartTime = new TimeSpan(20, 30, 0),
                    EndTime = new TimeSpan(22, 0, 0),
                    Capacity = 40,
                    IsActive = true
                }
            );
        }
    }
}