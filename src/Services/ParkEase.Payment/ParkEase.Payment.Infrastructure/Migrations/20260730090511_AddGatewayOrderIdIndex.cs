using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.Payment.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayOrderIdIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_payments_gateway_order_id",
                table: "payments",
                column: "gateway_order_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_payments_gateway_order_id",
                table: "payments");
        }
    }
}
