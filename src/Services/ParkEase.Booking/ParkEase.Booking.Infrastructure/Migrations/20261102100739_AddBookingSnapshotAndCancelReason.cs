using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.Booking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingSnapshotAndCancelReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cancel_reason",
                table: "bookings",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lot_name",
                table: "bookings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plate_number",
                table: "bookings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "spot_number",
                table: "bookings",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "spot_type",
                table: "bookings",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cancel_reason",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "lot_name",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "plate_number",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "spot_number",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "spot_type",
                table: "bookings");
        }
    }
}
