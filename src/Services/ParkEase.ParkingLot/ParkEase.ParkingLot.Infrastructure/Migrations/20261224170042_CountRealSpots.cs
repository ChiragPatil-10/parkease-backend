using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.ParkingLot.Infrastructure.Migrations
{
    /// <summary>
    /// total_spots used to be a number the manager typed. That number moves to planned_spots, and total_spots and
    /// available_spots start again at 0: the Spot service sends the real counts of every lot when it starts.
    /// The scaffolded type change of rejected_at was left out, like the other timestamp columns before it.
    /// </summary>
    public partial class CountRealSpots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "planned_spots",
                table: "parking_lots",
                type: "integer",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE parking_lots SET planned_spots = total_spots, total_spots = 0, available_spots = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // available_spots keeps its real value, which never exceeds the real total.
            migrationBuilder.Sql(
                "UPDATE parking_lots SET total_spots = GREATEST(total_spots, COALESCE(planned_spots, total_spots));");

            migrationBuilder.DropColumn(
                name: "planned_spots",
                table: "parking_lots");
        }
    }
}
