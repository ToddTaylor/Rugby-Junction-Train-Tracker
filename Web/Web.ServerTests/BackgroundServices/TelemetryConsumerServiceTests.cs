using Web.Server.BackgroundServices;

namespace Web.ServerTests.BackgroundServices
{
    [TestClass]
    public class TelemetryConsumerServiceTests
    {
        [TestMethod]
        public void MaxConcurrency_IsOne_SoReadingsForOneTrainCannotOverwriteEachOther()
        {
            // Processing two readings at once let a stale write move a train's map pin back to the
            // beacon it had left. See the remarks on TelemetryConsumerService.MaxConcurrency.
            Assert.AreEqual(1, TelemetryConsumerService.MaxConcurrency);
        }
    }
}
