using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.ParkingLot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemoveImageUrls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "image_urls",
                table: "parking_lots");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "image_urls",
                table: "parking_lots",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }
    }
}
