using Web.Server.BackgroundServices;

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
    }
}
