using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace API_Restaurant.Migrations
{
    /// <inheritdoc />
    public partial class AddDinnerSlots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Thêm cột nullable để không gây lỗi với dữ liệu cũ
            migrationBuilder.AddColumn<int>(
                name: "DinnerSlotId",
                table: "Reservations",
                type: "int",
                nullable: true);

            // 2. Tạo bảng DinnerSlots
            migrationBuilder.CreateTable(
                name: "DinnerSlots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(
                        type: "nvarchar(50)",
                        maxLength: 50,
                        nullable: false),
                    StartTime = table.Column<TimeSpan>(
                        type: "time",
                        nullable: false),
                    EndTime = table.Column<TimeSpan>(
                        type: "time",
                        nullable: false),
                    Capacity = table.Column<int>(
                        type: "int",
                        nullable: false),
                    IsActive = table.Column<bool>(
                        type: "bit",
                        nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DinnerSlots", x => x.Id);
                });

            // 3. Thêm ba lượt phục vụ cố định
            migrationBuilder.InsertData(
                table: "DinnerSlots",
                columns: new[]
                {
            "Id", "Capacity", "EndTime", "IsActive", "Name", "StartTime"
                },
                values: new object[,]
                {
            {
                1, 40, new TimeSpan(0, 19, 0, 0, 0),
                true, "Early Dinner", new TimeSpan(0, 17, 30, 0, 0)
            },
            {
                2, 40, new TimeSpan(0, 20, 30, 0, 0),
                true, "Main Dinner", new TimeSpan(0, 19, 0, 0, 0)
            },
            {
                3, 40, new TimeSpan(0, 22, 0, 0, 0),
                true, "Late Dinner", new TimeSpan(0, 20, 30, 0, 0)
            }
                });

            // 4. Gán lượt phục vụ mặc định cho các đặt bàn cũ
            migrationBuilder.Sql(@"
        UPDATE Reservations
        SET DinnerSlotId = 1
        WHERE DinnerSlotId IS NULL;
    ");

            // 5. Tạo index
            migrationBuilder.CreateIndex(
                name: "IX_Reservations_DinnerSlotId",
                table: "Reservations",
                column: "DinnerSlotId");

            // 6. Tạo khóa ngoại
            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_DinnerSlots_DinnerSlotId",
                table: "Reservations",
                column: "DinnerSlotId",
                principalTable: "DinnerSlots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_DinnerSlots_DinnerSlotId",
                table: "Reservations");

            migrationBuilder.DropTable(
                name: "DinnerSlots");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_DinnerSlotId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "DinnerSlotId",
                table: "Reservations");
        }
    }
}
