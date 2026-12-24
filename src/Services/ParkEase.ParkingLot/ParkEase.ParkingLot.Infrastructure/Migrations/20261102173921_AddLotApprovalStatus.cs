using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ParkEase.ParkingLot.Infrastructure.Migrations
{
    /// <summary>
    /// Adds the approval state (approval_status, stored as a string) and rejected_at.
    /// is_approved stays as a stored column (search, gRPC, Spot and Booking read it) and
    /// is true only for 'Approved'.
    ///
    /// NOTE: the generated scaffold also contained unrelated snapshot drift (dropping
    /// row_version and converting timestamp columns); that was deliberately removed so
    /// this migration only touches the approval columns.
    /// </summary>
    public partial class AddLotApprovalStatus : Migration
    {
        /// <summary>Existing approved lots become Approved, everything else Pending.</summary>
        public const string BackfillSql =
            "UPDATE parking_lots SET approval_status = CASE WHEN is_approved THEN 'Approved' ELSE 'Pending' END;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "approval_status",
                table: "parking_lots",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<DateTime>(
                name: "rejected_at",
                table: "parking_lots",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(BackfillSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "approval_status",
                table: "parking_lots");

            migrationBuilder.DropColumn(
                name: "rejected_at",
                table: "parking_lots");
        }
    }
}
