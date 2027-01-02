using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Web.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddTimetableDirectionAndHeading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Direction",
                table: "BeaconRailroads");

            migrationBuilder.AddColumn<string>(
                name: "TimetableDirection",
                table: "Subdivisions",
                type: "TEXT",
                nullable: false,
                defaultValue: "NorthSouth");

            migrationBuilder.AddColumn<int>(
                name: "Heading",
                table: "MapPins",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Heading",
                table: "MapPinHistories",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TimetableDirection",
                table: "Subdivisions");

            migrationBuilder.DropColumn(
                name: "Heading",
                table: "MapPins");

            migrationBuilder.DropColumn(
                name: "Heading",
                table: "MapPinHistories");

            migrationBuilder.AddColumn<string>(
                name: "Direction",
                table: "BeaconRailroads",
                type: "TEXT",
                nullable: false,
                defaultValue: "All");
        }
    }
}
