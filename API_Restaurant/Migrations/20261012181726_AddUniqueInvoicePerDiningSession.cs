using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Restaurant.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueInvoicePerDiningSession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_DiningSessionId",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_DiningSessionId",
                table: "Invoices",
                column: "DiningSessionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_DiningSessionId",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_DiningSessionId",
                table: "Invoices",
                column: "DiningSessionId");
        }
    }
}
