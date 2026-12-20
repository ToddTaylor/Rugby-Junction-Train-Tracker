using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Web.Server.Migrations
{
    /// <inheritdoc />
    public partial class AmtrakPollSecondsAndNextStation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "PollIntervalMinutes",
                table: "AmtrakPollingConfigurations",
                newName: "PollIntervalSeconds");

            // Minutes become seconds. A row still on the old 2-minute default moves to the new 30-second default,
            // since the old default left Amtrak pins minutes behind the train.
            migrationBuilder.Sql(
                "UPDATE AmtrakPollingConfigurations SET PollIntervalSeconds = " +
                "CASE WHEN PollIntervalSeconds = 2 THEN 30 ELSE PollIntervalSeconds * 60 END;");

            migrationBuilder.AddColumn<string>(
                name: "NextStationCode",
                table: "PassengerMapPins",
                type: "TEXT",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NextStationCode",
                table: "PassengerMapPins");

            migrationBuilder.Sql(
                "UPDATE AmtrakPollingConfigurations SET PollIntervalSeconds = " +
                "MAX(1, MIN(30, (PollIntervalSeconds + 59) / 60));");

            migrationBuilder.RenameColumn(
                name: "PollIntervalSeconds",
                table: "AmtrakPollingConfigurations",
                newName: "PollIntervalMinutes");
        }
    }
}
