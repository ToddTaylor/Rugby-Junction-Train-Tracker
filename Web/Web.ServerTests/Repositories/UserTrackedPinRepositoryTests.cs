using Microsoft.EntityFrameworkCore;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Repositories;

namespace Web.ServerTests.Repositories
{
    [TestClass]
    public class UserTrackedPinRepositoryTests
    {
        private static TelemetryDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<TelemetryDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            return new TelemetryDbContext(options);
        }

        private static UserTrackedPin TrackedPin(int id, int userId, int mapPinId, int? beaconId, int? subdivisionId) => new()
        {
            ID = id,
            UserId = userId,
            MapPinId = mapPinId,
            BeaconID = beaconId,
            SubdivisionID = subdivisionId,
            Color = "#FF3366",
            ExpiresUtc = DateTime.UtcNow.AddHours(12),
            CreatedAt = DateTime.UtcNow,
            LastUpdate = DateTime.UtcNow
        };

        [TestMethod]
        public async Task UpdateLocationByMapPinIdAsync_MovesEveryUsersTrackedPinOnTheMapPin()
        {
            await using var context = CreateContext();
            context.UserTrackedPins.AddRange(
                TrackedPin(1, userId: 1, mapPinId: 100, beaconId: 12, subdivisionId: 1),
                TrackedPin(2, userId: 2, mapPinId: 100, beaconId: null, subdivisionId: null),
                TrackedPin(3, userId: 1, mapPinId: 200, beaconId: 12, subdivisionId: 1));
            await context.SaveChangesAsync();

            var repository = new UserTrackedPinRepository(context);

            var moved = await repository.UpdateLocationByMapPinIdAsync(100, beaconId: 7, subdivisionId: 4);

            CollectionAssert.AreEquivalent(new[] { 1, 2 }, moved.Select(p => p.ID).ToArray());
            var stored = await context.UserTrackedPins.OrderBy(p => p.ID).ToListAsync();
            Assert.AreEqual((7, 4), (stored[0].BeaconID!.Value, stored[0].SubdivisionID!.Value));
            Assert.AreEqual((7, 4), (stored[1].BeaconID!.Value, stored[1].SubdivisionID!.Value));
            Assert.AreEqual((12, 1), (stored[2].BeaconID!.Value, stored[2].SubdivisionID!.Value), "Another map pin's tracked pin must not move.");
        }

        private static UserTrackedPin TrackedPin(int id, int mapPinId, string symbol, int expiresInHours)
        {
            var pin = TrackedPin(id, userId: 1, mapPinId, beaconId: 7, subdivisionId: 4);
            pin.Symbol = symbol;
            pin.ExpiresUtc = DateTime.UtcNow.AddHours(expiresInHours);
            return pin;
        }

        [TestMethod]
        public async Task AddAsync_ReplacesTheUsersExistingRowsForTheMapPin()
        {
            await using var context = CreateContext();
            context.UserTrackedPins.AddRange(
                TrackedPin(1, mapPinId: 100, "OLD", expiresInHours: -1),
                TrackedPin(2, userId: 2, mapPinId: 100, beaconId: 7, subdivisionId: 4),
                TrackedPin(3, mapPinId: 200, "OTHER", expiresInHours: 12));
            await context.SaveChangesAsync();

            await new UserTrackedPinRepository(context).AddAsync(TrackedPin(4, mapPinId: 100, "NEW", expiresInHours: 12));

            CollectionAssert.AreEquivalent(new[] { 2, 3, 4 }, context.UserTrackedPins.Select(p => p.ID).ToArray());
        }

        [TestMethod]
        public async Task UpdateMapPinIdAsync_KeepsOneRow_WhenTheUserHasDuplicatesOnBothMapPins()
        {
            await using var context = CreateContext();
            context.UserTrackedPins.AddRange(
                TrackedPin(1, mapPinId: 100, "FIRST", expiresInHours: 5),
                TrackedPin(2, mapPinId: 100, "SECOND", expiresInHours: 6),
                TrackedPin(3, mapPinId: 200, "THIRD", expiresInHours: 7),
                TrackedPin(4, mapPinId: 200, "FOURTH", expiresInHours: 8));
            await context.SaveChangesAsync();

            await new UserTrackedPinRepository(context).UpdateMapPinIdAsync(100, 200);

            var stored = await context.UserTrackedPins.SingleAsync();
            Assert.AreEqual((4, 200, "SECOND"), (stored.ID, stored.MapPinId, stored.Symbol));
        }

        [TestMethod]
        public async Task UpdateMapPinIdAsync_MovesTheActiveRow_WhenTheDestinationRowHasExpired()
        {
            await using var context = CreateContext();
            context.UserTrackedPins.AddRange(
                TrackedPin(1, mapPinId: 100, "ACTIVE", expiresInHours: 5),
                TrackedPin(2, mapPinId: 200, "EXPIRED", expiresInHours: -1));
            await context.SaveChangesAsync();

            await new UserTrackedPinRepository(context).UpdateMapPinIdAsync(100, 200);

            var stored = await context.UserTrackedPins.SingleAsync();
            Assert.AreEqual((1, 200, "ACTIVE"), (stored.ID, stored.MapPinId, stored.Symbol));
        }

        [TestMethod]
        public async Task UpdateLocationByMapPinIdAsync_ReturnsNothing_WhenLocationIsUnchanged()
        {
            await using var context = CreateContext();
            context.UserTrackedPins.Add(TrackedPin(1, userId: 1, mapPinId: 100, beaconId: 7, subdivisionId: 4));
            await context.SaveChangesAsync();

            var repository = new UserTrackedPinRepository(context);

            var moved = await repository.UpdateLocationByMapPinIdAsync(100, beaconId: 7, subdivisionId: 4);

            Assert.AreEqual(0, moved.Count);
        }
    }
}
