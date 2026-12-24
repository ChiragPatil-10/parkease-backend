using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.Notification.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationSummaryFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "booking_id",
                table: "notification_logs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "message",
                table: "notification_logs",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "title",
                table: "notification_logs",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lot_name",
                table: "booking_driver_map",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "spot_number",
                table: "booking_driver_map",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total_amount",
                table: "booking_driver_map",
                type: "numeric(18,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "booking_id",
                table: "notification_logs");

            migrationBuilder.DropColumn(
                name: "message",
                table: "notification_logs");

            migrationBuilder.DropColumn(
                name: "title",
                table: "notification_logs");

            migrationBuilder.DropColumn(
                name: "lot_name",
                table: "booking_driver_map");

            migrationBuilder.DropColumn(
                name: "spot_number",
                table: "booking_driver_map");

            migrationBuilder.DropColumn(
                name: "total_amount",
                table: "booking_driver_map");
        }
    }
}
