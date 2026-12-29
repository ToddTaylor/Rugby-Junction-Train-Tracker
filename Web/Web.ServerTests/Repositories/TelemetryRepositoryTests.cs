using Moq;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.ServerTests.Repositories
{
    [TestClass]
    public class TelemetryRepositoryTests
    {
        private static readonly DateTime Now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

        private SqliteTestDatabase _database = null!;
        private TelemetryRepository _repository = null!;

        [TestInitialize]
        public async Task Setup()
        {
            _database = new SqliteTestDatabase();
            await _database.AddBeaconsAsync("Slinger", "Ackerville", "Silent");
            _database.Context.Telemetries.AddRange(
                Reading(1, beaconID: 1, addressID: 100, "EOT", minutesAgo: 3, pressure: 90m),
                Reading(2, beaconID: 2, addressID: 200, "HOT", minutesAgo: 1, pressure: 100m),
                Reading(3, beaconID: 1, addressID: 100, "DPU", minutesAgo: 2, pressure: 9.5m, trainID: 7),
                Reading(4, beaconID: 2, addressID: 300, "EOT", minutesAgo: 1, pressure: null));
            await _database.Context.SaveChangesAsync();
            _repository = new TelemetryRepository(_database.NewContext(), Mock.Of<ITimeProvider>());
        }

        [TestCleanup]
        public void Cleanup() => _database.Dispose();

        private static Telemetry Reading(int id, int beaconID, int addressID, string source, int minutesAgo, decimal? pressure, int? trainID = null) => new()
        {
            ID = id,
            BeaconID = beaconID,
            AddressID = addressID,
            Source = source,
            TrainID = trainID,
            BrakePipePressure = pressure,
            CreatedAt = Now.AddMinutes(-minutesAgo),
            LastUpdate = Now.AddMinutes(-minutesAgo)
        };

        private async Task<int[]> IdsAsync(TelemetryLogQuery query) =>
            (await _repository.GetPageAsync(query)).Items.Select(t => t.ID).ToArray();

        [TestMethod]
        public async Task GetPageAsync_ReturnsOnePageNewestFirst_AndCountsEveryMatch()
        {
            var (first, total) = await _repository.GetPageAsync(new TelemetryLogQuery { PageSize = 3 });

            CollectionAssert.AreEqual(new[] { 4, 2, 3 }, first.Select(t => t.ID).ToArray());
            Assert.AreEqual(4, total);
            Assert.AreEqual("Ackerville", first[0].Beacon.Name);
            CollectionAssert.AreEqual(new[] { 1 }, await IdsAsync(new TelemetryLogQuery { Page = 1, PageSize = 3 }));
        }

        [TestMethod]
        public async Task GetPageAsync_CombinesFilters()
        {
            CollectionAssert.AreEqual(new[] { 3, 1 }, await IdsAsync(new TelemetryLogQuery { BeaconNames = ["Slinger"] }));
            CollectionAssert.AreEqual(new[] { 1 }, await IdsAsync(new TelemetryLogQuery { BeaconNames = ["Slinger"], Sources = ["EOT", "HOT"] }));
            CollectionAssert.AreEqual(new[] { 4, 2 }, await IdsAsync(new TelemetryLogQuery { AddressIDs = [200, 300] }));
            CollectionAssert.AreEqual(new[] { 3 }, await IdsAsync(new TelemetryLogQuery { TrainIDs = [7] }));
            Assert.AreEqual(0, (await _repository.GetPageAsync(new TelemetryLogQuery { MapPinIDs = [-1] })).TotalCount);
        }

        [TestMethod]
        [DataRow("beaconName")]
        [DataRow("mapPinID")]
        [DataRow("addressID")]
        [DataRow("trainID")]
        [DataRow("moving")]
        [DataRow("brakePipePressure")]
        [DataRow("source")]
        [DataRow("discarded")]
        [DataRow("lastUpdate")]
        [DataRow("unknown")]
        public async Task GetPageAsync_CanSortByEveryColumn(string column)
        {
            Assert.AreEqual(4, (await IdsAsync(new TelemetryLogQuery { SortBy = column, Descending = false })).Length);
        }

        [TestMethod]
        public async Task GetPageAsync_SortsPressureAsANumber()
        {
            CollectionAssert.AreEqual(new[] { 2, 1, 3, 4 }, await IdsAsync(new TelemetryLogQuery { SortBy = "brakePipePressure" }));
        }

        [TestMethod]
        [DataRow(-5, 0, 1)]
        [DataRow(0, 1000, 4)]
        [DataRow(int.MaxValue, 100, 0)]
        public async Task GetPageAsync_KeepsThePageWithinLimits(int page, int pageSize, int expectedRows)
        {
            Assert.AreEqual(expectedRows, (await IdsAsync(new TelemetryLogQuery { Page = page, PageSize = pageSize })).Length);
        }

        [TestMethod]
        public async Task GetBeaconNamesAsync_ListsOnlyBeaconsWithTelemetry()
        {
            CollectionAssert.AreEqual(new[] { "Ackerville", "Slinger" }, await _repository.GetBeaconNamesAsync());
        }
    }
}
