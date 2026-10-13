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
            builder.Entity<Invoice>()
                .Property(x => x.Subtotal)
                .HasPrecision(18, 2);

            builder.Entity<InvoiceDetail>()
                .Property(x => x.Subtotal)
                .HasPrecision(18, 2);

            builder.Entity<InvoiceDetail>()
                .Property(x => x.UnitPrice)
                .HasPrecision(18, 2);

            builder.Entity<Menu>()
                .Property(x => x.Price)
                .HasPrecision(18, 2);

            builder.Entity<OrderDetail>()
                .Property(x => x.UnitPrice)
                .HasPrecision(18, 2);

            builder.Entity<PaymentTransaction>()
                .Property(x => x.Amount)
                .HasPrecision(18, 2);

            builder.Entity<RestaurantTable>()
                .Property(x => x.DepositAmount)
                .HasPrecision(18, 2);

            builder.Entity<RestaurantTable>()
                .Property(x => x.PositionX)
                .HasPrecision(9, 4);

            builder.Entity<RestaurantTable>()
                .Property(x => x.PositionY)
                .HasPrecision(9, 4);
            builder.Entity<InvoiceDetail>()
                .HasOne(d => d.Invoice)
                .WithMany(i => i.InvoiceDetails)
                .HasForeignKey(d => d.InvoiceId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<InvoiceDetail>()
                .HasOne(d => d.OrderDetail)
                .WithMany()
                .HasForeignKey(d => d.OrderDetailId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<Reservation>()
                .HasOne(r => r.DinnerSlot)
                .WithMany(s => s.Reservations)
                .HasForeignKey(r => r.DinnerSlotId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<DinnerSlot>().HasData(
    new DinnerSlot
    {
        Id = 1,
        Name = "Early Dinner",
        StartTime = new TimeSpan(17, 30, 0),
        EndTime = new TimeSpan(19, 0, 0),
        IsActive = true
    },
    new DinnerSlot
    {
        Id = 2,
        Name = "Main Dinner",
        StartTime = new TimeSpan(19, 0, 0),
        EndTime = new TimeSpan(20, 30, 0),
        IsActive = true
    },
    new DinnerSlot
    {
        Id = 3,
        Name = "Late Dinner",
        StartTime = new TimeSpan(20, 30, 0),
        EndTime = new TimeSpan(22, 0, 0),
        IsActive = true
    }
);
            builder.Entity<PaymentTransaction>()
    .ToTable("PaymentTransactions", table =>
    {
        table.HasCheckConstraint(
            "CK_PaymentTransactions_ExactlyOneTarget",
            """
            (
                [InvoiceId] IS NOT NULL
                AND [ReservationId] IS NULL
            )
            OR
            (
                [InvoiceId] IS NULL
                AND [ReservationId] IS NOT NULL
            )
            """);
    });
            builder.Entity<PaymentTransaction>()
    .HasOne(p => p.Reservation)
    .WithMany()
    .HasForeignKey(p => p.ReservationId)
    .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<PaymentTransaction>()
                .HasOne(p => p.Invoice)
                .WithMany()
                .HasForeignKey(p => p.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<PaymentTransaction>()
                .HasIndex(p => p.PayOSOrderCode)
                .IsUnique()
                .HasFilter("[PayOSOrderCode] IS NOT NULL");
            builder.Entity<Invoice>()
    .HasIndex(i => i.DiningSessionId)
    .IsUnique();
            builder.Entity<PaymentTransaction>()
    .HasIndex(p => p.InvoiceId)
    .IsUnique()
    .HasFilter(
        "[InvoiceId] IS NOT NULL " +
        "AND [TransactionType] = 'Payment' " +
        "AND [PaymentMethod] = 'BankTransfer' " +
        "AND [Status] = 'Pending'");
        }
    }
}