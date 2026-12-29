using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Web.Server.Migrations
{
    /// <summary>
    /// Train SDR decodes the DPU channels itself and no beacon PC runs SoftDPU, so its expected count is dropped.
    /// </summary>
    public partial class RemoveExpectedSoftDpuCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExpectedSoftDpuCount",
                table: "Beacons");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExpectedSoftDpuCount",
                table: "Beacons",
                type: "INTEGER",
                nullable: true);
        }
    }
}
