using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.Booking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLotStatusCreatedAtIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_bookings_lot_id_status_created_at",
                table: "bookings",
                columns: new[] { "lot_id", "status", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bookings_lot_id_status_created_at",
                table: "bookings");
        }
    }
}
