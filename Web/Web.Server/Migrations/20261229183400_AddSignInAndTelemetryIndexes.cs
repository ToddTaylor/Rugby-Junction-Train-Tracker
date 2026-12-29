using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Web.Server.Migrations
{
    /// <summary>
    /// Indexes the lookups made on every signed-in request and every telemetry packet, and allows a user one tracked
    /// pin row per map pin. Older versions could store several, so all but the one that expires last are deleted first.
    /// </summary>
    public partial class AddSignInAndTelemetryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM "UserTrackedPins"
                WHERE "ID" IN (
                    SELECT "ID" FROM (
                        SELECT "ID", ROW_NUMBER() OVER (
                            PARTITION BY "UserId", "MapPinId" ORDER BY "ExpiresUtc" DESC, "ID" DESC) AS "Position"
                        FROM "UserTrackedPins")
                    WHERE "Position" > 1);
                """);

            migrationBuilder.DropIndex(
                name: "IX_UserTrackedPins_UserId",
                table: "UserTrackedPins");

            migrationBuilder.CreateIndex(
                name: "IX_UserTrackedPins_UserId_MapPinId",
                table: "UserTrackedPins",
                columns: new[] { "UserId", "MapPinId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Telemetries_AddressID_CreatedAt",
                table: "Telemetries",
                columns: new[] { "AddressID", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Telemetries_LastUpdate",
                table: "Telemetries",
                column: "LastUpdate");

            migrationBuilder.CreateIndex(
                name: "IX_Telemetries_TrainID_CreatedAt",
                table: "Telemetries",
                columns: new[] { "TrainID", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MapPinHistories_BeaconID_SubdivisionId_LastUpdate",
                table: "MapPinHistories",
                columns: new[] { "BeaconID", "SubdivisionId", "LastUpdate" });

            migrationBuilder.CreateIndex(
                name: "IX_MapPinHistories_OriginalMapPinID",
                table: "MapPinHistories",
                column: "OriginalMapPinID");

            migrationBuilder.CreateIndex(
                name: "IX_AuthTokens_Token",
                table: "AuthTokens",
                column: "Token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserTrackedPins_UserId_MapPinId",
                table: "UserTrackedPins");

            migrationBuilder.DropIndex(
                name: "IX_Telemetries_AddressID_CreatedAt",
                table: "Telemetries");

            migrationBuilder.DropIndex(
                name: "IX_Telemetries_LastUpdate",
                table: "Telemetries");

            migrationBuilder.DropIndex(
                name: "IX_Telemetries_TrainID_CreatedAt",
                table: "Telemetries");

            migrationBuilder.DropIndex(
                name: "IX_MapPinHistories_BeaconID_SubdivisionId_LastUpdate",
                table: "MapPinHistories");

            migrationBuilder.DropIndex(
                name: "IX_MapPinHistories_OriginalMapPinID",
                table: "MapPinHistories");

            migrationBuilder.DropIndex(
                name: "IX_AuthTokens_Token",
                table: "AuthTokens");

            migrationBuilder.CreateIndex(
                name: "IX_UserTrackedPins_UserId",
                table: "UserTrackedPins",
                column: "UserId");
        }
    }
}
