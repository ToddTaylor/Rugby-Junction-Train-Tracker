using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text.Json;
using Web.Server.BackgroundServices;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Hubs;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services;
using Web.ServerTests.Services;

namespace Web.ServerTests.BackgroundServices
{
    [TestClass]
    public class TrainsBetweenBeaconsMonitorServiceTests
    {
        private static readonly DateTime Start = new(2027, 1, 1, 14, 0, 0, DateTimeKind.Utc);

        private readonly Mock<ITimeProvider> _time = new();
        private readonly Mock<IBeaconRailroadService> _beaconRailroads = new();
        private readonly Mock<IMapPinService> _mapPins = new();
        private readonly Mock<IClientProxy> _clients = new();
        private readonly List<TrainsBetweenBeaconsDTO> _sent = [];
        private readonly TrainsBetweenBeaconsStore _store = new(NullLogger<TrainsBetweenBeaconsStore>.Instance);
        private SqliteTestDatabase _database = null!;
        private TrainsBetweenBeaconsMonitorService _service = null!;

        [TestInitialize]
        public async Task Setup()
        {
            _database = new SqliteTestDatabase();
            var histories = new MapPinHistoryRepository(_database.Context, _time.Object);
            _time.Setup(t => t.UtcNow).Returns(Start);
            await histories.AddAsync(History("Allenton"));
            _time.Setup(t => t.UtcNow).Returns(Start.AddMinutes(20));
            await histories.AddAsync(History("Lomira"));
            await histories.AddAsync(new MapPinHistory { BeaconID = 1, SubdivisionId = 11, OriginalMapPinID = 99 });

            _beaconRailroads.Setup(b => b.GetAllAsync(false)).ReturnsAsync(() => TestBeacons.All());
            _mapPins.Setup(m => m.GetMapPinsAsync(It.IsAny<int?>())).ReturnsAsync(
            [
                new MapPin { ID = 7, BeaconID = TestBeacons.Id("Lomira"), SubdivisionId = 14, Direction = "N", Moving = true, LastUpdate = Start.AddMinutes(20) }
            ]);

            _clients.Setup(c => c.SendCoreAsync(NotificationMethods.TrainsBetweenBeaconsUpdate, It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
                .Callback((string _, object?[] args, CancellationToken _) => _sent.Add((TrainsBetweenBeaconsDTO)args[0]!))
                .Returns(Task.CompletedTask);
            var hubClients = new Mock<IHubClients>();
            hubClients.Setup(c => c.All).Returns(_clients.Object);
            var hub = new Mock<IHubContext<NotificationHub>>();
            hub.Setup(h => h.Clients).Returns(hubClients.Object);

            var services = new ServiceCollection()
                .AddSingleton(_time.Object)
                .AddSingleton(_beaconRailroads.Object)
                .AddSingleton(_mapPins.Object)
                .AddSingleton<IMapPinHistoryRepository>(histories)
                .BuildServiceProvider();
            _service = new TrainsBetweenBeaconsMonitorService(
                services.GetRequiredService<IServiceScopeFactory>(), _store, hub.Object, NullLogger<TrainsBetweenBeaconsMonitorService>.Instance);

            static MapPinHistory History(string beacon) => new() { BeaconID = TestBeacons.Id(beacon), SubdivisionId = 14, OriginalMapPinID = 7 };
        }

        [TestCleanup]
        public void Cleanup() => _database.Dispose();

        private async Task CheckAtAsync(double minute)
        {
            _time.Setup(t => t.UtcNow).Returns(Start.AddMinutes(minute));
            await _service.CheckOnceAsync(CancellationToken.None);
        }

        [TestMethod]
        public async Task CheckOnce_SendsTheTrainsOnlyWhenTheyChange()
        {
            await CheckAtAsync(30);
            await CheckAtAsync(31);
            Assert.AreEqual(1, _sent.Count);
            Assert.AreEqual("Fond du Lac", _sent[0].Trains.Single().NextBeacons.Single().BeaconName);

            await CheckAtAsync(60);
            Assert.AreEqual(TrainBetweenBeaconsStatus.Overdue, _sent[1].Trains.Single().Status);

            await CheckAtAsync(81);
            Assert.AreEqual(0, _sent[2].Trains.Count);
            Assert.AreEqual(3, _sent.Count);
        }

        [TestMethod]
        public async Task CheckOnce_KeepsTheSegmentsForMapsThatOpen_ButDoesNotPushThem()
        {
            await CheckAtAsync(30);

            Assert.AreEqual(16, _store.Current.Segments.Count);
            Assert.AreEqual(_store.Current.SegmentsVersion, _sent.Single().SegmentsVersion);
            var pushed = JsonSerializer.Serialize<object>(_sent.Single(), JsonSerializerOptions.Web);
            Assert.IsFalse(pushed.Contains("\"segments\""));
            StringAssert.Contains(pushed, "\"status\":\"BetweenBeacons\"");
        }

        [TestMethod]
        public async Task CheckOnce_RebuildsTheSegments_WhenABeaconIsRemoved()
        {
            await CheckAtAsync(30);
            _beaconRailroads.Setup(b => b.GetAllAsync(false)).ReturnsAsync(() => TestBeacons.All().Where(b => b.Beacon!.Name != "Fond du Lac"));
            await CheckAtAsync(31);

            Assert.AreNotEqual(_sent[0].SegmentsVersion, _sent[1].SegmentsVersion);
            Assert.AreEqual("Oshkosh", _sent[1].Trains.Single().NextBeacons.Single().BeaconName);
        }
    }
}
