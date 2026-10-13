using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API_Restaurant.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDinnerSlotCapacity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Capacity",
                table: "DinnerSlots");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "RestaurantTables",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "RestaurantTables");

            migrationBuilder.AddColumn<int>(
                name: "Capacity",
                table: "DinnerSlots",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "DinnerSlots",
                keyColumn: "Id",
                keyValue: 1,
                column: "Capacity",
                value: 40);

            migrationBuilder.UpdateData(
                table: "DinnerSlots",
                keyColumn: "Id",
                keyValue: 2,
                column: "Capacity",
                value: 40);

            migrationBuilder.UpdateData(
                table: "DinnerSlots",
                keyColumn: "Id",
                keyValue: 3,
                column: "Capacity",
                value: 40);
        }
    }
}
