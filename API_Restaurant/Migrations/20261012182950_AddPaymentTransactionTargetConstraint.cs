using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Restaurant.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentTransactionTargetConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentTransactions_ExactlyOneTarget",
                table: "PaymentTransactions",
                sql: "(\r\n    [InvoiceId] IS NOT NULL\r\n    AND [ReservationId] IS NULL\r\n)\r\nOR\r\n(\r\n    [InvoiceId] IS NULL\r\n    AND [ReservationId] IS NOT NULL\r\n)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentTransactions_ExactlyOneTarget",
                table: "PaymentTransactions");
        }
    }
}
