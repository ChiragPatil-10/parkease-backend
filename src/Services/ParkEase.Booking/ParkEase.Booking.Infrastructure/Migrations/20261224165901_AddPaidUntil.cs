using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.Booking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaidUntil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "paid_until",
                table: "bookings",
                type: "timestamp without time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "paid_until",
                table: "bookings");
        }
    }
}
