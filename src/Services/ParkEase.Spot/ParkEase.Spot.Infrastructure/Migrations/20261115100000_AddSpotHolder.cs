using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.Spot.Infrastructure.Migrations
{
    /// <summary>
    /// Records who holds a Reserved/Occupied spot and since when. Both columns are nullable and
    /// existing rows keep NULL (a "legacy" row with no known holder); no data is rewritten.
    /// </summary>
    // The [DbContext] and [Migration] attributes live in AddSpotHolder.Designer.cs, like generated migrations.
    public partial class AddSpotHolder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "reserved_at",
                table: "parking_spots",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reserved_by_booking_id",
                table: "parking_spots",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "reserved_at",
                table: "parking_spots");

            migrationBuilder.DropColumn(
                name: "reserved_by_booking_id",
                table: "parking_spots");
        }
    }
}
