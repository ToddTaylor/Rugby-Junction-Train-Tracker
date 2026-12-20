using Microsoft.AspNetCore.SignalR;
using Moq;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Hubs;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class PassengerMapPinServiceTests
    {
        private static readonly DateTime ReportedAt = new(2026, 12, 20, 16, 50, 40, DateTimeKind.Utc);

        private Mock<IPassengerMapPinRepository> _repository = null!;
        private Mock<IClientProxy> _allClients = null!;
        private PassengerRouteShapeStore _store = null!;
        private PassengerMapPinService _service = null!;

        [TestInitialize]
        public void Setup()
        {
            _repository = new Mock<IPassengerMapPinRepository>();
            _repository.Setup(r => r.UpsertAsync(It.IsAny<PassengerMapPin>())).ReturnsAsync((PassengerMapPin p) => p);

            _allClients = new Mock<IClientProxy>();
            var clients = new Mock<IHubClients>();
            clients.Setup(c => c.All).Returns(_allClients.Object);
            var hubContext = new Mock<IHubContext<NotificationHub>>();
            hubContext.Setup(h => h.Clients).Returns(clients.Object);

            _store = new PassengerRouteShapeStore();
            _service = new PassengerMapPinService(_repository.Object, hubContext.Object, _store);
        }

        private static PassengerMapPin Pin(double longitude = -87.5, DateTime? reportedAt = null) => new()
        {
            Provider = "Amtrak",
            RouteName = "Hiawatha",
            TrainNum = "331",
            TrainId = "331-20",
            Heading = "Eastbound",
            Latitude = 43.0,
            Longitude = longitude,
            Velocity = 79,
            NextStationCode = "MKE",
            UpdatedAt = reportedAt ?? ReportedAt,
        };

        private void VerifyPinSent(Times times)
        {
            _allClients.Verify(c => c.SendCoreAsync(
                NotificationMethods.PassengerPinUpdate,
                It.IsAny<object[]>(),
                It.IsAny<CancellationToken>()), times);
        }

        [TestMethod]
        public async Task UpsertAsync_SavesAndSendsANewTrain()
        {
            _repository.Setup(r => r.GetByTrainIdAsync("331-20")).ReturnsAsync((PassengerMapPin?)null);

            var dto = await _service.UpsertAsync(Pin());

            Assert.IsNotNull(dto);
            _repository.Verify(r => r.UpsertAsync(It.IsAny<PassengerMapPin>()), Times.Once);
            VerifyPinSent(Times.Once());
        }

        [TestMethod]
        public async Task UpsertAsync_SkipsTheSameReport()
        {
            _repository.Setup(r => r.GetByTrainIdAsync("331-20")).ReturnsAsync(Pin());

            var dto = await _service.UpsertAsync(Pin());

            Assert.IsNull(dto);
            _repository.Verify(r => r.UpsertAsync(It.IsAny<PassengerMapPin>()), Times.Never);
            VerifyPinSent(Times.Never());
        }

        [TestMethod]
        public async Task UpsertAsync_SavesAndSendsANewReport()
        {
            _repository.Setup(r => r.GetByTrainIdAsync("331-20")).ReturnsAsync(Pin());

            var dto = await _service.UpsertAsync(Pin(longitude: -87.45, reportedAt: ReportedAt.AddMinutes(1)));

            Assert.IsNotNull(dto);
            Assert.AreEqual(-87.45, dto.Longitude);
            VerifyPinSent(Times.Once());
        }

        [TestMethod]
        public async Task UpsertAsync_SendsThePathAhead_WhenTheTrackIsKnown()
        {
            _repository.Setup(r => r.GetByTrainIdAsync("331-20")).ReturnsAsync((PassengerMapPin?)null);
            var lons = new[] { -88.0, -87.5, -87.0 };
            _store.Replace(new AmtrakGtfsData(
                new Dictionary<string, RouteShape> { ["19"] = new RouteShape("19", [43.0, 43.0, 43.0], lons) },
                new Dictionary<string, IReadOnlyList<string>> { ["331"] = ["19"] },
                new Dictionary<string, IReadOnlyList<string>>(),
                new Dictionary<string, GeoPoint>(),
                ReportedAt));

            var dto = await _service.UpsertAsync(Pin(longitude: -87.75));

            Assert.IsNotNull(dto);
            Assert.IsTrue(dto.PathAhead.Count >= 2);
            Assert.AreEqual(-87.75, dto.PathAhead[0][1], 1e-6);
            Assert.IsTrue(dto.PathAhead[^1][1] > -87.75);
        }

        [TestMethod]
        public async Task GetPassengerMapPinsAsync_HasNoPath_ForOtherProviders()
        {
            var lons = new[] { -88.0, -87.5, -87.0 };
            _store.Replace(new AmtrakGtfsData(
                new Dictionary<string, RouteShape> { ["19"] = new RouteShape("19", [43.0, 43.0, 43.0], lons) },
                new Dictionary<string, IReadOnlyList<string>> { ["331"] = ["19"] },
                new Dictionary<string, IReadOnlyList<string>>(),
                new Dictionary<string, GeoPoint>(),
                ReportedAt));
            var via = Pin();
            via.Provider = "Via";
            _repository.Setup(r => r.GetAllAsync()).ReturnsAsync([via]);

            PassengerMapPinDTO pin = (await _service.GetPassengerMapPinsAsync()).Single();

            Assert.AreEqual(0, pin.PathAhead.Count);
        }

        [TestMethod]
        public async Task DeleteMissingRunsAsync_RemovesRunsTheProviderNoLongerLists()
        {
            _repository
                .Setup(r => r.DeleteByTrainNumberExceptAsync("7", It.Is<IReadOnlyCollection<string>>(ids => ids.SequenceEqual(new[] { "7-19", "7-20" }))))
                .ReturnsAsync(["7-1", "7-13"]);

            await _service.DeleteMissingRunsAsync("7", ["7-19", "7-20"]);

            _allClients.Verify(c => c.SendCoreAsync(
                NotificationMethods.PassengerPinRemoved,
                It.IsAny<object[]>(),
                It.IsAny<CancellationToken>()), Times.Exactly(2));
        }
    }
}
