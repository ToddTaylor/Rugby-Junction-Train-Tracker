using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Web.Server.Data;

namespace Web.ServerTests.Data;

[TestClass]
public class SignInAndTelemetryIndexesMigrationTests
{
    [TestMethod]
    public async Task Migration_KeepsTheTrackedPinRowThatExpiresLast_AndThenRefusesDuplicates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new TelemetryDbContext(new DbContextOptionsBuilder<TelemetryDbContext>().UseSqlite(connection).Options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261229135049_RemoveExpectedSoftDpuCount");
        // Off so the test needs no users or map pins. Set here because earlier migrations turn foreign keys back on.
        await context.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = 0;");
        await InsertAsync(connection, id: 1, userId: 1, mapPinId: 100, expires: "2026-12-29 10:00:00");
        await InsertAsync(connection, id: 2, userId: 1, mapPinId: 100, expires: "2026-12-29 22:00:00");
        await InsertAsync(connection, id: 3, userId: 1, mapPinId: 100, expires: "2026-12-29 09:00:00");
        await InsertAsync(connection, id: 4, userId: 2, mapPinId: 100, expires: "2026-12-29 09:00:00");
        await InsertAsync(connection, id: 5, userId: 1, mapPinId: 200, expires: "2026-12-29 09:00:00");

        await migrator.MigrateAsync();

        CollectionAssert.AreEquivalent(new[] { 2, 4, 5 }, await context.UserTrackedPins.Select(p => p.ID).ToArrayAsync());
        await Assert.ThrowsExceptionAsync<SqliteException>(
            () => InsertAsync(connection, id: 6, userId: 1, mapPinId: 100, expires: "2026-12-30 09:00:00"));
    }

    private static async Task InsertAsync(SqliteConnection connection, int id, int userId, int mapPinId, string expires)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO UserTrackedPins (ID, UserId, MapPinId, Color, ExpiresUtc, CreatedAt, LastUpdate)
            VALUES ($id, $userId, $mapPinId, '#FF3366', $expires, $expires, $expires)
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$mapPinId", mapPinId);
        command.Parameters.AddWithValue("$expires", expires);
        await command.ExecuteNonQueryAsync();
    }
}
