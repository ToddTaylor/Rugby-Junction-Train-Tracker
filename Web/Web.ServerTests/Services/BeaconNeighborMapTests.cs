using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class BeaconNeighborMapTests
    {
        private static readonly Lazy<IReadOnlyDictionary<string, TrackNetwork>> Track = new(TrackNetwork.LoadAll);
        private static readonly Lazy<BeaconNeighborMap> Map = new(() => BeaconNeighborMap.Build(TestBeacons.All(), Track.Value));

        private static RailroadBeacon Cn(string name) => new(TestBeacons.Cn, TestBeacons.Id(name));

        private static List<string> OnwardNames(OnwardTrack? onward, RailroadBeacon at) =>
            onward!.Segments.Select(s => TestBeacons.All().First(b => b.BeaconID == s.Other(at).BeaconID).Beacon!.Name).Order().ToList();

        [TestMethod]
        public void Build_FindsNeighborsAlongTheTrack_AcrossSubdivisions()
        {
            var expected = new (int Railroad, string A, string B, double Miles)[]
            {
                (TestBeacons.Cn, "Oshkosh", "Dale", 27.5),
                (TestBeacons.Cn, "Dale", "Waupaca", 21.2),
                (TestBeacons.Cn, "Waupaca", "Amherst", 12.7),
                (TestBeacons.Cn, "Amherst", "Junction City", 26.6),
                (TestBeacons.Cn, "Junction City", "Hewitt", 17.1),
                (TestBeacons.Cn, "Junction City", "Mosinee", 15.3),
                (TestBeacons.Cn, "Waukesha", "Sussex", 11),
                (TestBeacons.Cn, "Sussex", "Rugby Jct", 8.6),
                (TestBeacons.Cn, "Rugby Jct", "Allenton", 12.5),
                (TestBeacons.Cn, "Allenton", "Lomira", 13),
                (TestBeacons.Cn, "Lomira", "Fond du Lac", 13.4),
                (TestBeacons.Cn, "Fond du Lac", "Oshkosh", 15.9),
                (TestBeacons.Cpkc, "Sturtevant", "Wauwatosa", 29),
                (TestBeacons.Cpkc, "Wauwatosa", "Oconomowoc", 27.4),
                (TestBeacons.Cpkc, "Oconomowoc", "Columbus", 32),
                (TestBeacons.Wsor, "Rugby Jct", "West Slinger", 8.8),
            };

            static string Key(int railroad, int a, int b) => $"{railroad}:{Math.Min(a, b)}-{Math.Max(a, b)}";
            CollectionAssert.AreEquivalent(
                expected.Select(e => Key(e.Railroad, TestBeacons.Id(e.A), TestBeacons.Id(e.B))).ToList(),
                Map.Value.Segments.Select(s => s.ID).ToList());

            foreach (var (railroad, a, b, miles) in expected)
            {
                var segment = Map.Value.Segments.Single(s => s.ID == Key(railroad, TestBeacons.Id(a), TestBeacons.Id(b)));
                Assert.AreEqual(miles, segment.Path.Miles, 1.2, $"{a} to {b}");
            }
        }

        [TestMethod]
        public void Build_PathRunsFromTheFirstBeaconToTheSecond()
        {
            foreach (var segment in Map.Value.Segments)
            {
                foreach (var (beacon, point) in new[] { (segment.First, segment.Path.Points[0]), (segment.Second, segment.Path.Points[^1]) })
                {
                    Assert.IsTrue(
                        TestBeacons.All().Where(b => b.BeaconID == beacon.BeaconID && b.Subdivision.RailroadID == beacon.RailroadID)
                            .Any(b => GeoMath.DistanceMiles(b.Latitude, b.Longitude, point.Latitude, point.Longitude) < 0.3),
                        segment.ID);
                }
            }
        }

        [TestMethod]
        public void Build_WithoutABeacon_JoinsTheOnesOnEitherSide()
        {
            var map = BeaconNeighborMap.Build(TestBeacons.All().Where(b => b.Beacon!.Name != "Sussex"), Track.Value);

            Assert.IsTrue(map.Segments.Any(s =>
                s.First == Cn("Waukesha") && s.Second == Cn("Rugby Jct") && Math.Abs(s.Path.Miles - 19.6) < 1));
        }

        [TestMethod]
        public void Build_LeavesOutBeaconsAwayFromTheTrackAndUnknownRailroads()
        {
            var rows = TestBeacons.All().Where(b => b.Beacon!.Name is "Waukesha" or "Lomira" && b.Subdivision.RailroadID == TestBeacons.Cn).ToList();
            rows[0].Latitude = 0;
            rows[0].Longitude = 0;
            Assert.AreEqual(0, BeaconNeighborMap.Build(rows, Track.Value).Segments.Count);

            rows = TestBeacons.All();
            rows.ForEach(r => r.Subdivision.Railroad.Name = "Nowhere Central");
            Assert.AreEqual(0, BeaconNeighborMap.Build(rows, Track.Value).Segments.Count);
        }

        [TestMethod]
        [DataRow("Lomira", "Allenton", "N", "Fond du Lac")]
        [DataRow("Fond du Lac", "Lomira", "N", "Oshkosh")]
        [DataRow("Fond du Lac", "Oshkosh", "S", "Lomira")]
        // The train was not heard at the beacons in between.
        [DataRow("Lomira", "Waukesha", "N", "Fond du Lac")]
        // The previous beacon wins over a compass direction that disagrees with it.
        [DataRow("Lomira", "Allenton", "S", "Fond du Lac")]
        public void GetOnward_KeepsGoingAwayFromThePreviousBeacon(string at, string cameFrom, string direction, string next)
        {
            CollectionAssert.AreEqual(new[] { next }, OnwardNames(Map.Value.GetOnward(Cn(at), Cn(cameFrom), direction), Cn(at)));
        }

        [TestMethod]
        public void GetOnward_PastAJunction_ReturnsBothWays()
        {
            var at = Cn("Junction City");

            CollectionAssert.AreEqual(new[] { "Hewitt", "Mosinee" }, OnwardNames(Map.Value.GetOnward(at, Cn("Amherst"), "NW"), at));
        }

        [TestMethod]
        public void GetOnward_WithoutAPreviousBeacon_UsesTheDirection()
        {
            CollectionAssert.AreEqual(new[] { "Lomira" }, OnwardNames(Map.Value.GetOnward(Cn("Allenton"), null, "N"), Cn("Allenton")));
            Assert.IsNull(Map.Value.GetOnward(Cn("Allenton"), null, null));
        }

        [TestMethod]
        public void GetOnward_PastTheLastBeacon_FollowsTheTrackAwayFromIt()
        {
            var onward = Map.Value.GetOnward(Cn("Mosinee"), Cn("Junction City"), "N")!;

            Assert.AreEqual(0, onward.Segments.Count);
            Assert.AreEqual(BeaconNeighborMap.AheadMiles, onward.Ahead!.Miles, 1);
            Assert.IsTrue(onward.Ahead.Points[^1].Latitude > onward.Ahead.Points[0].Latitude + 0.03);
        }

        [TestMethod]
        public void GetOnward_AtABeaconWithNoNeighbors_FollowsTheTrackInTheDirection()
        {
            var eagle = new RailroadBeacon(TestBeacons.Wsor, TestBeacons.Id("Eagle"));

            Assert.IsFalse(Map.Value.HasNeighbors(eagle));
            var ahead = Map.Value.GetOnward(eagle, Cn("Waukesha"), "SW")!.Ahead!;
            Assert.IsTrue(ahead.Points[^1].Longitude < ahead.Points[0].Longitude);
        }
    }
}
