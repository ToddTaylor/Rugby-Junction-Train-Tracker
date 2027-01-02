using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Hubs;
using Web.Server.Mappers;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services;
using Web.Server.Services.Processors;
using Web.Server.Services.Rules;

namespace Web.ServerTests.Services
{
    /// <summary>
    /// Replays readings through MapPinService with the real repositories, rules and processors, using a new
    /// database context for each reading as TelemetryConsumerService does.
    /// </summary>
    [TestClass]
    public class MapPinMergeReplayTests
    {
        private const int A = 1;
        private const int B = 2;

        private static readonly DateTime Start = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

        private readonly Mock<ITimeProvider> _time = new();
        private readonly Mock<IClientProxy> _clients = new();
        private readonly Mock<IHubContext<NotificationHub>> _hub = new();
        private SqliteTestDatabase _database = null!;

        [TestInitialize]
        public async Task Setup()
        {
            _database = new SqliteTestDatabase();
            await _database.AddBeaconsAsync("South", "North");
            foreach (var beaconRailroad in _database.Context.BeaconRailroads)
            {
                beaconRailroad.MultipleTracks = true;
                beaconRailroad.Milepost = beaconRailroad.BeaconID * 11;
                beaconRailroad.Latitude = 43 + beaconRailroad.BeaconID * 0.16;
                beaconRailroad.Longitude = -88.2;
            }
            foreach (var subdivision in _database.Context.Set<Subdivision>())
            {
                subdivision.DpuCapable = true;
            }
            await _database.Context.SaveChangesAsync();

            var hubClients = new Mock<IHubClients>();
            hubClients.Setup(c => c.All).Returns(_clients.Object);
            hubClients.Setup(c => c.Group(It.IsAny<string>())).Returns(_clients.Object);
            _hub.Setup(h => h.Clients).Returns(hubClients.Object);
        }

        [TestCleanup]
        public void Cleanup() => _database.Dispose();

        private MapPinService CreateService(TelemetryDbContext context)
        {
            var config = new TypeAdapterConfig();
            config.Scan(typeof(MapsterProfile).Assembly);
            var mapper = new ServiceMapper(new ServiceCollection().BuildServiceProvider(), config);
            var settings = new ConfigurationBuilder().Build();

            var mapPins = new MapPinRepository(context, _time.Object);
            var telemetries = new TelemetryRepository(context, _time.Object);
            var trackageRights = new Mock<ISubdivisionTrackageRightRepository>().Object;
            var beaconRailroads = new BeaconRailroadService(
                new BeaconRailroadRepository(context, _time.Object), _time.Object, _hub.Object, Mock.Of<IServerHealthService>(), mapper);
            var hotEot = new HotEotMapPinProcessor(mapPins, telemetries, NullLogger<HotEotMapPinProcessor>.Instance);

            return new MapPinService(
                beaconRailroads,
                new MapPinHistoryService(new MapPinHistoryRepository(context, _time.Object), beaconRailroads, _time.Object, settings),
                mapPins,
                _hub.Object,
                mapper,
                _time.Object,
                telemetries,
                new MapPinRuleEngine([new TrackageRightsRule(trackageRights)]),
                new TelemetryRuleEngine([new DpuAntiPingPongRule(telemetries), new EotHotAntiPingPongRule(telemetries), new TrainSpeedSanityCheckRule(telemetries)]),
                trackageRights,
                new UserTrackedPinRepository(context),
                new MapPinMergeService(new MapPinMergeRepository(context, _time.Object), mapPins, telemetries, _time.Object),
                Mock.Of<ITrainsBetweenBeaconsStore>(s => s.NeighborMap == BeaconNeighborMap.Empty),
                NullLogger<MapPinService>.Instance,
                settings,
                new Dictionary<string, IMapPinProcessor>
                {
                    [SourceEnum.DPU] = new DpuMapPinProcessor(mapPins, NullLogger<DpuMapPinProcessor>.Instance),
                    [SourceEnum.HOT] = hotEot,
                    [SourceEnum.EOT] = hotEot
                });
        }

        /// <summary>Processes one reading. A DPU's train ID is its address divided by 10.</summary>
        private async Task HearAsync(double minute, int beaconId, string source, int address)
        {
            var now = Start.AddMinutes(minute);
            _time.Setup(t => t.UtcNow).Returns(now);

            await using var context = _database.NewContext();
            var telemetry = await new TelemetryRepository(context, _time.Object).AddAsync(new Telemetry
            {
                BeaconID = beaconId,
                Beacon = (await new BeaconRepository(context, _time.Object).GetByIdAsync(beaconId))!,
                AddressID = address,
                TrainID = source == SourceEnum.DPU ? address / 10 : null,
                Source = source,
                CreatedAt = now,
                LastUpdate = now
            });
            await CreateService(context).UpsertMapPin(telemetry);
        }

        /// <summary>One train's HOT, DPU and EOT passing a beacon, four minutes from head to rear.</summary>
        private async Task PassAsync(double minute, int beaconId, int hotEot, int dpu)
        {
            await HearAsync(minute, beaconId, SourceEnum.HOT, hotEot);
            await HearAsync(minute + 1, beaconId, SourceEnum.DPU, dpu);
            await HearAsync(minute + 2, beaconId, SourceEnum.EOT, hotEot);
            await HearAsync(minute + 3, beaconId, SourceEnum.DPU, dpu);
            await HearAsync(minute + 4, beaconId, SourceEnum.EOT, hotEot);
        }

        private Task<List<MapPin>> GetPinsAsync() => _database.NewContext().MapPins.Include(p => p.Addresses).ToListAsync();

        private async Task SetEnabledAsync(bool enabled) =>
            await new MapPinMergeRepository(_database.NewContext(), _time.Object).SetMovementMergeEnabledAsync(enabled);

        [TestMethod]
        public async Task OneTrain_IsOnePin_AfterItsSecondBeacon()
        {
            await PassAsync(0, A, hotEot: 5000, dpu: 120);

            var separate = await GetPinsAsync();
            Assert.AreEqual(2, separate.Count, "One beacon is not enough evidence.");
            var dpuPin = separate.Single(p => p.Addresses.Any(a => a.Source == SourceEnum.DPU));
            using (var context = _database.NewContext())
            {
                context.UserTrackedPins.Add(new UserTrackedPin { UserId = 1, MapPinId = dpuPin.ID, BeaconID = A, SubdivisionID = 1, Color = "#FF3366", ExpiresUtc = DateTime.UtcNow.AddDays(1) });
                await context.SaveChangesAsync();
            }

            await PassAsync(20, B, hotEot: 5000, dpu: 120);

            var pin = (await GetPinsAsync()).Single();
            Assert.AreEqual("N", pin.Direction);
            Assert.AreEqual(0, pin.Heading);
            Assert.AreEqual(B, pin.BeaconID);
            CollectionAssert.AreEquivalent(new[] { "DPU", "EOT", "HOT" }, pin.Addresses.Select(a => a.Source).ToArray());

            using var check = _database.NewContext();
            Assert.AreEqual(pin.ID, check.UserTrackedPins.Single().MapPinId);
            Assert.IsTrue(check.Telemetries.All(t => t.MapPinID == pin.ID && !t.Discarded && t.DiscardReason == null));

            var merge = check.MapPinMerges.Single();
            Assert.AreEqual(MapPinMergeKind.Movement, merge.Kind);
            Assert.AreEqual(pin.ID, merge.SurvivingMapPinID);
            var note = check.Telemetries.Single(t => t.Note != null).Note;
            StringAssert.Contains(note, $"Combined pin {merge.RemovedMapPinID} (");
            StringAssert.EndsWith(note, "heard together at South and North, both N");
        }

        [TestMethod]
        public async Task MergedTrain_StaysOnePin_WhenItMovesOn()
        {
            await PassAsync(0, A, hotEot: 5000, dpu: 120);
            await PassAsync(20, B, hotEot: 5000, dpu: 120);
            await PassAsync(90, A, hotEot: 5000, dpu: 120);

            var pin = (await GetPinsAsync()).Single();
            Assert.AreEqual(A, pin.BeaconID);
            Assert.AreEqual("S", pin.Direction);
            Assert.AreEqual(180, pin.Heading);
        }

        [TestMethod]
        public async Task SwitchedOff_KeepsThePinsSeparate()
        {
            await SetEnabledAsync(false);

            await PassAsync(0, A, hotEot: 5000, dpu: 120);
            await PassAsync(20, B, hotEot: 5000, dpu: 120);

            Assert.AreEqual(2, (await GetPinsAsync()).Count);
            Assert.AreEqual(0, _database.NewContext().MapPinMerges.Count());
        }

        [TestMethod]
        public async Task TwoTrainsTenMinutesApart_AreTwoPins_EachWithItsOwnDpu()
        {
            await PassAsync(0, A, hotEot: 5000, dpu: 120);
            await PassAsync(10, A, hotEot: 6000, dpu: 340);
            await PassAsync(20, B, hotEot: 5000, dpu: 120);
            await PassAsync(30, B, hotEot: 6000, dpu: 340);

            var trains = (await GetPinsAsync())
                .Select(p => string.Join("+", p.Addresses.Select(a => a.AddressID).Distinct().Order()))
                .Order().ToArray();
            CollectionAssert.AreEqual(new[] { "120+5000", "340+6000" }, trains);
        }

        [TestMethod]
        public async Task TwoTrainsSideBySide_AreNeverCombinedWrongly()
        {
            foreach (var (minute, beacon) in new[] { (0, A), (20, B) })
            {
                await HearAsync(minute, beacon, SourceEnum.HOT, 5000);
                await HearAsync(minute + 0.5, beacon, SourceEnum.HOT, 6000);
                await HearAsync(minute + 1, beacon, SourceEnum.DPU, 120);
                await HearAsync(minute + 1.5, beacon, SourceEnum.DPU, 340);
            }

            Assert.AreEqual(4, (await GetPinsAsync()).Count, "Either HOT could belong to either DPU.");
        }

        [TestMethod]
        public async Task DpuTrainWhoseOwnHeadIsStillAtThePreviousBeacon_IsNotGivenToAnotherTrain()
        {
            // Two trains leave A together. At B, only the first train's HOT and the second train's DPU are heard.
            await HearAsync(0, A, SourceEnum.HOT, 5000);
            await HearAsync(1, A, SourceEnum.HOT, 6000);
            await HearAsync(2, A, SourceEnum.DPU, 340);
            await HearAsync(12, B, SourceEnum.HOT, 5000);
            await HearAsync(13, B, SourceEnum.DPU, 340);

            Assert.AreEqual(3, (await GetPinsAsync()).Count);
        }

        [TestMethod]
        public async Task SingleTrackBeacon_KeepsOppositeTrainsSeparate_AndRecordsMerges()
        {
            await SetEnabledAsync(false);
            using (var context = _database.NewContext())
            {
                context.BeaconRailroads.Single(br => br.BeaconID == B).MultipleTracks = false;
                await context.SaveChangesAsync();
            }

            await HearAsync(0, A, SourceEnum.HOT, 5000);
            await HearAsync(20, B, SourceEnum.HOT, 5000);
            using (var context = _database.NewContext())
            {
                // A southbound DPU pin at the same beacon.
                context.MapPins.Add(new MapPin
                {
                    BeaconID = B, SubdivisionId = 1, CreatedRailroadID = 1, Direction = "S", CreatedAt = Start.AddMinutes(20), LastUpdate = Start.AddMinutes(20),
                    Addresses = [new Address { AddressID = 340, DpuTrainID = 34, Source = SourceEnum.DPU }]
                });
                await context.SaveChangesAsync();
            }
            await HearAsync(21, B, SourceEnum.HOT, 5000);
            Assert.AreEqual(2, (await GetPinsAsync()).Count, "Opposite directions.");

            using (var context = _database.NewContext())
            {
                context.MapPins.Single(p => p.Direction == "S").Direction = null;
                await context.SaveChangesAsync();
            }
            await HearAsync(21.5, B, SourceEnum.HOT, 5000);

            Assert.AreEqual(1, (await GetPinsAsync()).Count, "An unknown direction still merges, with the switch off.");
            using var check = _database.NewContext();
            Assert.AreEqual(MapPinMergeKind.SingleTrack, check.MapPinMerges.Single().Kind);
            StringAssert.Contains(check.Telemetries.Single(t => t.Note != null).Note, "(DPU train 34) into this pin: heard at this single-track beacon");
        }

        [TestMethod]
        public async Task MergeLog_ReturnsTheNewestPageWithDetails()
        {
            await PassAsync(0, A, hotEot: 5000, dpu: 120);
            await PassAsync(20, B, hotEot: 5000, dpu: 120);
            await PassAsync(60, A, hotEot: 7000, dpu: 560);
            await PassAsync(80, B, hotEot: 7000, dpu: 560);

            using var context = _database.NewContext();
            var service = new MapPinMergeService(new MapPinMergeRepository(context, _time.Object), null!, null!, _time.Object);
            var page = await service.GetPageAsync(0, 1);

            Assert.AreEqual(2, page.TotalCount);
            var merge = page.Items.Single();
            CollectionAssert.AreEquivalent(new[] { 7000, 560 },
                merge.SurvivingAddresses.Concat(merge.RemovedAddresses).Select(a => a.AddressID).Distinct().ToArray());
            CollectionAssert.AreEqual(new[] { "South", "North" }, merge.Evidence.Select(e => e.BeaconName).ToArray());
            Assert.AreEqual(DateTimeKind.Utc, merge.Evidence[0].RemovedFirstHeard.Kind);
            Assert.AreEqual("North", merge.BeaconName);
            Assert.AreEqual(1, (await service.GetPageAsync(1, 1)).Items.Count);
        }

        [TestMethod]
        public async Task Setting_IsOnUntilTurnedOff_AndIsOneRow()
        {
            var repository = new MapPinMergeRepository(_database.NewContext(), _time.Object);
            Assert.IsTrue(await repository.GetMovementMergeEnabledAsync());

            await repository.SetMovementMergeEnabledAsync(false);
            Assert.IsFalse(await repository.GetMovementMergeEnabledAsync());

            await repository.SetMovementMergeEnabledAsync(true);
            Assert.IsTrue(await repository.GetMovementMergeEnabledAsync());
            Assert.AreEqual(1, _database.NewContext().MapPinMergeConfigurations.Count());
        }
    }
}
