using Web.Server.Entities;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class MapPinMovementMatcherTests
    {
        private const int A = 1;
        private const int B = 2;
        private const int C = 3;

        private static readonly DateTime Start = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

        private static MapPin HotEot(string? direction = "N") => new()
        {
            Direction = direction,
            Addresses = [new Address { AddressID = 100, Source = "HOT" }, new Address { AddressID = 100, Source = "EOT" }]
        };

        private static MapPin Dpu(string? direction = "N") => new()
        {
            Direction = direction,
            Addresses = [new Address { AddressID = 900, DpuTrainID = 12, Source = "DPU" }]
        };

        /// <summary>Stays given newest first, as beacon, first minute and last minute.</summary>
        private static List<BeaconVisit> Visits(params (int Beacon, int First, int Last)[] visits) =>
            visits.Select(v => new BeaconVisit(v.Beacon, Start.AddMinutes(v.First), Start.AddMinutes(v.Last))).ToList();

        private static bool MovedTogether(MapPin first, List<BeaconVisit> firstVisits, MapPin second, List<BeaconVisit> secondVisits)
        {
            var result = MapPinMovementMatcher.MovedTogether(first, firstVisits, second, secondVisits);
            Assert.AreEqual(result, MapPinMovementMatcher.MovedTogether(second, secondVisits, first, firstVisits), "The order of the pins must not matter.");
            return result;
        }

        [TestMethod]
        public void MovedTogether_SameTrain()
        {
            Assert.IsTrue(MovedTogether(HotEot(), Visits((B, 20, 26), (A, 0, 6)), Dpu(), Visits((B, 22, 22), (A, 2, 7))));
        }

        [TestMethod]
        [DataRow("N", "S")]
        [DataRow("N", null)]
        [DataRow(null, null)]
        public void MovedTogether_NeedsTheSameKnownDirection(string? first, string? second)
        {
            Assert.IsFalse(MovedTogether(HotEot(first), Visits((B, 20, 26), (A, 0, 6)), Dpu(second), Visits((B, 22, 22), (A, 2, 7))));
        }

        [TestMethod]
        public void MovedTogether_NeedsTheSameTwoBeacons()
        {
            var hotEot = Visits((B, 20, 26), (A, 0, 6));

            Assert.IsFalse(MovedTogether(HotEot(), hotEot, Dpu(), Visits((B, 22, 22), (C, 2, 7))), "Different previous beacon.");
            Assert.IsFalse(MovedTogether(HotEot(), hotEot, Dpu(), Visits((B, 22, 22))), "Only one beacon.");
        }

        [TestMethod]
        public void MovedTogether_RejectsATrainFollowingTenMinutesBehind_ThoughTheirStaysOverlap()
        {
            Assert.IsFalse(MovedTogether(HotEot(), Visits((B, 20, 31), (A, 0, 11)), Dpu(), Visits((B, 30, 38), (A, 10, 18))));
        }

        [TestMethod]
        public void MovedTogether_RejectsAParkedTrainPassedByAnother()
        {
            // The HOT/EOT train sat at A for hours while the DPU train went by, then left and reached B behind it.
            Assert.IsFalse(MovedTogether(HotEot(), Visits((B, 224, 224), (A, 0, 212)), Dpu(), Visits((B, 220, 225), (A, 198, 203))));
        }

        [TestMethod]
        public void MovedTogether_RejectsStaysMoreThanTwoMinutesApart()
        {
            Assert.IsTrue(MovedTogether(HotEot(), Visits((B, 20, 21), (A, 0, 1)), Dpu(), Visits((B, 23, 23), (A, 3, 3))));
            Assert.IsFalse(MovedTogether(HotEot(), Visits((B, 20, 21), (A, 0, 1)), Dpu(), Visits((B, 24, 24), (A, 3, 3))));
        }

        [TestMethod]
        public void MovedTogether_NeedsOneHotEotPinAndOneDpuPin()
        {
            var visits = Visits((B, 20, 26), (A, 0, 6));
            var complete = HotEot();
            complete.Addresses.Add(new Address { AddressID = 901, DpuTrainID = 12, Source = "DPU" });

            Assert.IsFalse(MovedTogether(HotEot(), visits, HotEot(), visits));
            Assert.IsFalse(MovedTogether(Dpu(), visits, Dpu(), visits));
            Assert.IsFalse(MovedTogether(complete, visits, Dpu(), visits));
        }

        [TestMethod]
        public void MightBeSameTrain_AcceptsAPinHeardAtOnlyOneOfTheBeacons()
        {
            var dpu = Visits((B, 20, 22), (A, 0, 6));

            bool Might(MapPin pin, List<BeaconVisit> visits) => MapPinMovementMatcher.MightBeSameTrain(pin, visits, Dpu(), dpu, B, A);

            Assert.IsTrue(Might(HotEot(null), Visits((A, 1, 8))), "Not at B yet.");
            Assert.IsTrue(Might(HotEot(null), Visits((B, 21, 21))), "Missed at A.");
            Assert.IsFalse(Might(HotEot("S"), Visits((B, 21, 21), (C, 0, 0))), "Going the other way.");
            Assert.IsFalse(Might(HotEot(null), Visits((A, 1, 22))), "Still parked at A.");
            Assert.IsFalse(Might(HotEot(), Visits((B, 21, 21), (A, 15, 17))), "Left A much later.");
            Assert.IsFalse(Might(Dpu(), dpu), "The same kind of pin.");
        }

        [TestMethod]
        [DataRow("N", "S", true)]
        [DataRow("W", "E", true)]
        [DataRow("NW", "SE", true)]
        [DataRow("N", "NW", false)]
        [DataRow("N", "N", false)]
        [DataRow("N", null, false)]
        [DataRow(null, null, false)]
        public void AreOppositeDirections_ComparesKnownDirections(string? first, string? second, bool expected)
        {
            Assert.AreEqual(expected, MapPinMovementMatcher.AreOppositeDirections(first, second));
            Assert.AreEqual(expected, MapPinMovementMatcher.AreOppositeDirections(second, first));
        }

        [TestMethod]
        public void GetVisits_JoinsReadingsInARow_InTheOrderTheyWereProcessed()
        {
            Telemetry Reading(int id, int beacon, int minute) => new() { ID = id, BeaconID = beacon, CreatedAt = Start.AddMinutes(minute) };

            // Beacon B's clock is behind: its first reading looks older than A's last.
            var visits = MapPinMovementMatcher.GetVisits([Reading(3, A, 5), Reading(1, A, 0), Reading(4, B, 4), Reading(5, B, 6), Reading(2, A, 2)]);

            CollectionAssert.AreEqual(Visits((B, 4, 6), (A, 0, 5)), visits);
        }
    }
}
