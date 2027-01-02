using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Web.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddUserSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserSettings",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    TrainsBetweenBeaconsVisible = table.Column<bool>(type: "INTEGER", nullable: true),
                    TrainsBetweenBeaconsColor = table.Column<string>(type: "TEXT", nullable: true),
                    MilepostsVisible = table.Column<bool>(type: "INTEGER", nullable: true),
                    DefectDetectorsVisible = table.Column<bool>(type: "INTEGER", nullable: true),
                    SelectedRailroads = table.Column<string>(type: "TEXT", nullable: true),
                    MapTheme = table.Column<string>(type: "TEXT", nullable: true),
                    HourFormat = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                    LastUpdate = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSettings", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_UserSettings_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserSettings");
        }
    }
}
