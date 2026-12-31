using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Web.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddMapPinMergesAndTelemetryNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "Telemetries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MapPinMergeConfigurations",
                columns: table => new
                {
                    ID = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    MovementMergeEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    LastUpdate = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MapPinMergeConfigurations", x => x.ID);
                });

            migrationBuilder.CreateTable(
                name: "MapPinMerges",
                columns: table => new
                {
                    ID = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    BeaconID = table.Column<int>(type: "INTEGER", nullable: false),
                    BeaconName = table.Column<string>(type: "TEXT", nullable: false),
                    SubdivisionID = table.Column<int>(type: "INTEGER", nullable: false),
                    SubdivisionName = table.Column<string>(type: "TEXT", nullable: false),
                    Direction = table.Column<string>(type: "TEXT", nullable: true),
                    SurvivingMapPinID = table.Column<int>(type: "INTEGER", nullable: false),
                    RemovedMapPinID = table.Column<int>(type: "INTEGER", nullable: false),
                    SurvivingAddressesJson = table.Column<string>(type: "TEXT", nullable: false),
                    RemovedAddressesJson = table.Column<string>(type: "TEXT", nullable: false),
                    EvidenceJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    LastUpdate = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MapPinMerges", x => x.ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MapPinMerges_CreatedAt",
                table: "MapPinMerges",
                column: "CreatedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MapPinMergeConfigurations");

            migrationBuilder.DropTable(
                name: "MapPinMerges");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "Telemetries");
        }
    }
}
