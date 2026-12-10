using MapsterMapper;
using Microsoft.AspNetCore.SignalR;
using Moq;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Hubs;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class BeaconRailroadServiceTests
    {
        private Mock<IBeaconRailroadRepository> _repositoryMock = null!;
        private Mock<IServerHealthService> _serverHealthMock = null!;
        private Mock<IMapper> _mapperMock = null!;
        private Mock<IClientProxy> _allClientsMock = null!;
        private BeaconRailroadService _service = null!;

        [TestInitialize]
        public void Setup()
        {
            _repositoryMock = new Mock<IBeaconRailroadRepository>();
            _serverHealthMock = new Mock<IServerHealthService>();
            _mapperMock = new Mock<IMapper>();
            _allClientsMock = new Mock<IClientProxy>();

            var clientsMock = new Mock<IHubClients>();
            clientsMock.Setup(c => c.All).Returns(_allClientsMock.Object);
            var hubContextMock = new Mock<IHubContext<NotificationHub>>();
            hubContextMock.Setup(h => h.Clients).Returns(clientsMock.Object);

            _service = new BeaconRailroadService(
                _repositoryMock.Object,
                Mock.Of<ITimeProvider>(),
                hubContextMock.Object,
                _serverHealthMock.Object,
                _mapperMock.Object);
        }

        [TestMethod]
        public async Task SetEnabledAsync_Disable_TellsMapsToRemoveTheBeacon()
        {
            _repositoryMock
                .Setup(r => r.SetEnabledAsync(4, 7, false))
                .ReturnsAsync(new BeaconRailroad { BeaconID = 4, SubdivisionID = 7, Enabled = false });

            var result = await _service.SetEnabledAsync(4, 7, enabled: false);

            Assert.IsNotNull(result);
            _allClientsMock.Verify(c => c.SendCoreAsync(
                NotificationMethods.BeaconRemoved,
                It.Is<object[]>(args => args.Length == 1 && HasIds(args[0], 4, 7)),
                It.IsAny<CancellationToken>()), Times.Once);
            _allClientsMock.Verify(c => c.SendCoreAsync(
                NotificationMethods.BeaconUpdate, It.IsAny<object[]>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [TestMethod]
        public async Task SetEnabledAsync_Enable_SendsTheRowWithItsServerStatus()
        {
            var entity = new BeaconRailroad { BeaconID = 4, SubdivisionID = 7, Enabled = true };
            var dto = new BeaconRailroadDTO { BeaconID = 4, SubdivisionID = 7, Enabled = true };
            _repositoryMock.Setup(r => r.SetEnabledAsync(4, 7, true)).ReturnsAsync(entity);
            _mapperMock.Setup(m => m.Map<BeaconRailroadDTO>(entity)).Returns(dto);
            _serverHealthMock
                .Setup(s => s.GetMapStatusesAsync())
                .ReturnsAsync(new Dictionary<int, BeaconMapStatus> { [4] = new(ServerStatus.Online, []) });

            await _service.SetEnabledAsync(4, 7, enabled: true);

            Assert.IsTrue(dto.Online, "The map draws the beacon with its current status, not as offline.");
            _allClientsMock.Verify(c => c.SendCoreAsync(
                NotificationMethods.BeaconUpdate,
                It.Is<object[]>(args => args.Length == 1 && ((IEnumerable<BeaconRailroadDTO>)args[0]).Single() == dto),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [TestMethod]
        public async Task SetEnabledAsync_ReturnsNull_AndSendsNothing_WhenRowDoesNotExist()
        {
            _repositoryMock.Setup(r => r.SetEnabledAsync(4, 7, false)).ReturnsAsync((BeaconRailroad?)null);

            Assert.IsNull(await _service.SetEnabledAsync(4, 7, enabled: false));
            _allClientsMock.Verify(c => c.SendCoreAsync(It.IsAny<string>(), It.IsAny<object[]>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        private static bool HasIds(object payload, int beaconId, int subdivisionId)
        {
            var type = payload.GetType();
            return (int)type.GetProperty("beaconID")!.GetValue(payload)! == beaconId
                && (int)type.GetProperty("subdivisionID")!.GetValue(payload)! == subdivisionId;
        }
    }
}
