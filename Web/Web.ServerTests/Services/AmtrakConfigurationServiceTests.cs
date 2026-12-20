using Microsoft.AspNetCore.SignalR;
using Moq;
using Web.Server.Entities;
using Web.Server.Hubs;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class AmtrakConfigurationServiceTests
    {
        private Mock<IAmtrakPollingConfigurationRepository> _pollingRepository = null!;
        private AmtrakConfigurationService _service = null!;

        [TestInitialize]
        public void Setup()
        {
            _pollingRepository = new Mock<IAmtrakPollingConfigurationRepository>();
            _pollingRepository
                .Setup(r => r.UpsertAsync(It.IsAny<int>()))
                .ReturnsAsync((int seconds) => new AmtrakPollingConfiguration { ID = 1, PollIntervalSeconds = seconds });

            _service = new AmtrakConfigurationService(
                new Mock<IAmtrakTrackedTrainRepository>().Object,
                _pollingRepository.Object,
                new Mock<IPassengerMapPinRepository>().Object,
                new Mock<IHubContext<NotificationHub>>().Object);
        }

        [DataTestMethod]
        [DataRow(AmtrakPollingLimits.MinIntervalSeconds)]
        [DataRow(30)]
        [DataRow(AmtrakPollingLimits.MaxIntervalSeconds)]
        public async Task UpdatePollingConfigurationAsync_SavesSecondsInRange(int seconds)
        {
            var result = await _service.UpdatePollingConfigurationAsync(seconds);

            Assert.AreEqual(seconds, result.PollIntervalSeconds);
            _pollingRepository.Verify(r => r.UpsertAsync(seconds), Times.Once);
        }

        [DataTestMethod]
        [DataRow(AmtrakPollingLimits.MinIntervalSeconds - 1)]
        [DataRow(AmtrakPollingLimits.MaxIntervalSeconds + 1)]
        [DataRow(0)]
        public async Task UpdatePollingConfigurationAsync_RefusesSecondsOutOfRange(int seconds)
        {
            await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() => _service.UpdatePollingConfigurationAsync(seconds));

            _pollingRepository.Verify(r => r.UpsertAsync(It.IsAny<int>()), Times.Never);
        }

        [TestMethod]
        public async Task GetPollingConfigurationAsync_CreatesTheDefault_WhenNoneIsSaved()
        {
            _pollingRepository.Setup(r => r.GetAsync()).ReturnsAsync((AmtrakPollingConfiguration?)null);

            var result = await _service.GetPollingConfigurationAsync();

            Assert.AreEqual(AmtrakPollingLimits.DefaultIntervalSeconds, result.PollIntervalSeconds);
        }
    }
}
