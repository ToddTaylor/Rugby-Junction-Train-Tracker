using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class RecordCleanupServiceTests
    {
        private static readonly DateTime Now = new(2026, 11, 16, 12, 0, 0, DateTimeKind.Utc);

        [TestMethod]
        public async Task CleanUpOnce_RemovesOnlyRecordsPastTheirRetention()
        {
            using var database = new SqliteTestDatabase();
            await database.AddBeaconsAsync("Rugby Junction");
            var dbContext = database.Context;
            dbContext.Telemetries.AddRange(
                new Telemetry { ID = 1, BeaconID = 1, AddressID = 1, Source = "EOT", CreatedAt = Now.AddHours(-13), LastUpdate = Now.AddHours(-13) },
                new Telemetry { ID = 2, BeaconID = 1, AddressID = 1, Source = "EOT", CreatedAt = Now.AddHours(-11), LastUpdate = Now.AddHours(-11) });
            dbContext.MapPins.AddRange(
                new MapPin
                {
                    ID = 1, BeaconID = 1, SubdivisionId = 1, CreatedRailroadID = 1, CreatedAt = Now.AddHours(-13), LastUpdate = Now.AddHours(-13),
                    Addresses = [new Address { AddressID = 1, Source = "EOT" }]
                },
                new MapPin
                {
                    ID = 2, BeaconID = 1, SubdivisionId = 1, CreatedRailroadID = 1, CreatedAt = Now.AddHours(-11), LastUpdate = Now.AddHours(-11),
                    Addresses = [new Address { AddressID = 2, Source = "EOT" }]
                });
            dbContext.MapPinHistories.AddRange(
                new MapPinHistory { ID = 1, BeaconID = 1, SubdivisionId = 1, AddressesJson = "[]", CreatedAt = Now.AddHours(-49), LastUpdate = Now.AddHours(-49) },
                new MapPinHistory { ID = 2, BeaconID = 1, SubdivisionId = 1, AddressesJson = "[]", CreatedAt = Now.AddHours(-47), LastUpdate = Now.AddHours(-47) });
            dbContext.Users.Add(new User { ID = 2, FirstName = "Second", LastName = "User", Email = "second@example.com" });
            dbContext.AuthTokens.AddRange(
                new AuthToken { ID = 1, UserId = 1, Token = "expired", ExpiresUtc = Now.AddMinutes(-1) },
                new AuthToken { ID = 2, UserId = 1, Token = "valid", ExpiresUtc = Now.AddMinutes(1) });
            dbContext.UserTrackedPins.AddRange(
                new UserTrackedPin { ID = 3, UserId = 1, MapPinId = 1, Color = "#FF3366", ExpiresUtc = Now.AddMinutes(1) },
                new UserTrackedPin { ID = 1, UserId = 1, MapPinId = 2, Color = "#FF3366", ExpiresUtc = Now.AddMinutes(-1) },
                new UserTrackedPin { ID = 2, UserId = 2, MapPinId = 2, Color = "#FF3366", ExpiresUtc = Now.AddMinutes(1) });
            dbContext.MapPinMerges.AddRange(
                new MapPinMerge { ID = 1, Kind = MapPinMergeKind.Movement, CreatedAt = Now.AddDays(-31), LastUpdate = Now.AddDays(-31) },
                new MapPinMerge { ID = 2, Kind = MapPinMergeKind.Movement, CreatedAt = Now.AddDays(-29), LastUpdate = Now.AddDays(-29) });
            await dbContext.SaveChangesAsync();

            await TestableRecordCleanupService.CleanUpOnce(dbContext, Now);

            CollectionAssert.AreEqual(new[] { 2 }, dbContext.Telemetries.Select(t => t.ID).ToArray());
            CollectionAssert.AreEqual(new[] { 2 }, dbContext.MapPins.Select(p => p.ID).ToArray());
            CollectionAssert.AreEqual(new[] { 2 }, dbContext.MapPinHistories.Select(h => h.ID).ToArray());
            CollectionAssert.AreEqual(new[] { 2 }, dbContext.MapPinMerges.Select(m => m.ID).ToArray());
            CollectionAssert.AreEqual(new[] { 2 }, dbContext.UserTrackedPins.Select(p => p.ID).ToArray(), "Tracked pins go with their map pin.");
            CollectionAssert.AreEqual(new[] { 2 }, dbContext.Set<Address>().Select(a => a.AddressID).ToArray(), "Addresses go with their map pin.");
            CollectionAssert.AreEqual(new[] { 2 }, dbContext.AuthTokens.Select(t => t.ID).ToArray());
        }

        [TestMethod]
        public async Task FailedCleanup_IsLoggedAndDoesNotStopTheService()
        {
            var scopeFactory = new Mock<IServiceScopeFactory>();
            scopeFactory.Setup(f => f.CreateScope()).Throws(new InvalidOperationException("database is locked"));
            var logger = new Mock<ILogger<RecordCleanupService>>();
            var errorLogged = new TaskCompletionSource();
            logger
                .Setup(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
                .Callback(() => errorLogged.TrySetResult());

            using var service = new RecordCleanupService(scopeFactory.Object, logger.Object);
            await service.StartAsync(CancellationToken.None);

            await errorLogged.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.IsNotNull(service.ExecuteTask);
            Assert.IsFalse(service.ExecuteTask.IsCompleted, "The cleanup loop should keep running after a failed cycle.");

            await service.StopAsync(CancellationToken.None);
        }

        private sealed class TestableRecordCleanupService : RecordCleanupService
        {
            private TestableRecordCleanupService() : base(null!, null!) { }

            public static Task CleanUpOnce(TelemetryDbContext dbContext, DateTime utcNow) =>
                CleanUpOnceAsync(dbContext, utcNow, CancellationToken.None);
        }
    }
}
