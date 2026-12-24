using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.ParkingLot.Infrastructure.Migrations
{
    /// <summary>
    /// InitialCreate made row_version as a NOT NULL column. The entity stopped mapping it, so on a database built
    /// from the migrations every insert into parking_lots failed (23502). Nothing reads or writes the column.
    /// IF EXISTS: older development databases already lost it, and there this migration changes nothing.
    /// </summary>
    public partial class DropLegacyRowVersion : Migration
    {
        public const string DropSql = "ALTER TABLE parking_lots DROP COLUMN IF EXISTS row_version;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
            => migrationBuilder.Sql(DropSql);

        /// <summary>
        /// Deliberately empty. Restoring a NOT NULL column that nothing fills would bring the fault back.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
