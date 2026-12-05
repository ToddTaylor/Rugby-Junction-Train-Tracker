using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Web.Server.Migrations
{
    /// <summary>
    /// Beacon PCs run Rugby Junction Train SDR instead of AirSpy SDR#, so the SDR# and SDR# slice counts are
    /// replaced by a Train SDR count (one where SDR# was checked), and problems support users clear are stored.
    /// </summary>
    public partial class ReplaceSdrSharpWithTrainSdr : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExpectedTrainSdrCount",
                table: "Beacons",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql("UPDATE Beacons SET ExpectedTrainSdrCount = 1 WHERE ExpectedSdrSharpCount > 0;");

            migrationBuilder.DropColumn(
                name: "ExpectedSdrSharpCount",
                table: "Beacons");

            migrationBuilder.DropColumn(
                name: "ExpectedSdrSliceCount",
                table: "Beacons");

            migrationBuilder.AddColumn<string>(
                name: "ClearedAlerts",
                table: "BeaconServerStates",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClearedAlerts",
                table: "BeaconServerStates");

            migrationBuilder.AddColumn<int>(
                name: "ExpectedSdrSharpCount",
                table: "Beacons",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExpectedSdrSliceCount",
                table: "Beacons",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.DropColumn(
                name: "ExpectedTrainSdrCount",
                table: "Beacons");
        }
    }
}
