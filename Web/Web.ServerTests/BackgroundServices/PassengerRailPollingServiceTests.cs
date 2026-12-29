using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Web.Server.BackgroundServices;
using Web.Server.Entities;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.ServerTests.BackgroundServices
{
    [TestClass]
    public class PassengerRailPollingServiceTests
    {
        [TestMethod]
        public void NextDelay_SubtractsThePollTime_SoPollsStartOneIntervalApart()
        {
            var delay = PassengerRailPollingService.NextDelay(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(4));

            Assert.AreEqual(TimeSpan.FromSeconds(26), delay);
        }

        [TestMethod]
        public void NextDelay_WaitsAtLeastOneSecond_WhenAPollRunsLong()
        {
            var delay = PassengerRailPollingService.NextDelay(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(45));

            Assert.AreEqual(TimeSpan.FromSeconds(1), delay);
        }

        [TestMethod]
        public async Task Poll_FailedRequest_RemovesOnlyPinsWithAnOldReport()
        {
            var provider = new Mock<IPassengerRailProviderClient>();
            provider.Setup(p => p.GetTrainsAsync("7", It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));

            var before = DateTime.UtcNow;
            var pins = await PollAsync(provider);
            var after = DateTime.UtcNow;

            provider.Verify(p => p.GetTrainsAsync("7", It.IsAny<CancellationToken>()), Times.Exactly(3));
            pins.Verify(p => p.DeleteStaleAsync("7", It.Is<DateTime>(cutoff =>
                cutoff >= before - PassengerRailPollingService.StaleThreshold
                && cutoff <= after - PassengerRailPollingService.StaleThreshold)), Times.Once);
            pins.VerifyNoOtherCalls();
        }

        [TestMethod]
        public async Task Poll_ProviderListsNoTrains_RemovesTheTrainsPins()
        {
            var provider = new Mock<IPassengerRailProviderClient>();
            provider.Setup(p => p.GetTrainsAsync("7", It.IsAny<CancellationToken>())).ReturnsAsync([]);

            var pins = await PollAsync(provider);

            pins.Verify(p => p.DeleteByTrainNumberAsync("7"), Times.Once);
            pins.VerifyNoOtherCalls();
        }

        private static async Task<Mock<IPassengerMapPinService>> PollAsync(Mock<IPassengerRailProviderClient> provider)
        {
            var config = new Mock<IAmtrakPollingConfigurationRepository>();
            config.Setup(c => c.GetAsync()).ReturnsAsync(new AmtrakPollingConfiguration { PollIntervalSeconds = 30 });
            var trains = new Mock<IAmtrakTrackedTrainRepository>();
            trains.Setup(t => t.GetActiveAsync()).ReturnsAsync([new AmtrakTrackedTrain { TrainNumber = "7" }]);
            var pins = new Mock<IPassengerMapPinService>();

            await using var services = new ServiceCollection()
                .AddSingleton(config.Object)
                .AddSingleton(trains.Object)
                .AddSingleton(pins.Object)
                .AddSingleton(provider.Object)
                .BuildServiceProvider();

            using var service = new TestablePollingService(services.GetRequiredService<IServiceScopeFactory>());
            await service.PollOnce();
            return pins;
        }

        private sealed class TestablePollingService(IServiceScopeFactory scopeFactory)
            : PassengerRailPollingService(scopeFactory, NullLogger<PassengerRailPollingService>.Instance)
        {
            protected override IReadOnlyList<TimeSpan> RetryDelays { get; } = [TimeSpan.Zero, TimeSpan.Zero];

            public Task PollOnce() => PollOnceAsync(CancellationToken.None);
        }
    }
}
