using Web.Server.Services;
using static Web.Server.Services.PassengerRoutePathCalculator;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class PassengerRoutePathCalculatorTests
    {
        // A straight east-west track along latitude 43 from longitude -88 to -87 (about 50 miles),
        // laid as one line per direction, the way GTFS shapes are.
        private const double TrackLat = 43.0;

        private static AmtrakGtfsData CreateData()
        {
            var lons = Enumerable.Range(0, 101).Select(i => -88.0 + i * 0.01).ToArray();
            var lats = lons.Select(_ => TrackLat).ToArray();

            var eastbound = new RouteShape("east", lats, lons);
            var westbound = new RouteShape("west", lats.ToArray(), lons.Reverse().ToArray());

            return new AmtrakGtfsData(
                new Dictionary<string, RouteShape> { ["east"] = eastbound, ["west"] = westbound },
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
                {
                    ["331"] = ["east"],
                    ["330"] = ["west"],
                },
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Hiawatha Service"] = ["east", "west"],
                },
                new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
                {
                    ["MKE"] = new GeoPoint(TrackLat + 0.0005, -87.8),
                },
                new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc));
        }

        private static double PathMiles(IReadOnlyList<double[]> path)
        {
            var miles = 0.0;
            for (var i = 1; i < path.Count; i++)
            {
                miles += GeoMath.DistanceMiles(path[i - 1][0], path[i - 1][1], path[i][0], path[i][1]);
            }

            return miles;
        }

        [TestMethod]
        public void GetPathAhead_SnapsToTrack_AndReachesMaxPathMiles()
        {
            var path = GetPathAhead(CreateData(), new PathRequest("331", "Hiawatha", "Eastbound", TrackLat + 0.001, -87.955, null));

            Assert.AreEqual(TrackLat, path[0][0], 1e-6, "The first point is the reported position moved onto the track.");
            Assert.AreEqual(-87.955, path[0][1], 1e-6);
            Assert.AreEqual(MaxPathMiles, PathMiles(path), 0.05);
            Assert.IsTrue(path[^1][1] > path[0][1], "The path runs east, the way train 331 travels.");
            for (var i = 1; i < path.Count; i++)
            {
                Assert.IsTrue(path[i][1] > path[i - 1][1], "Points run in travel order.");
            }
        }

        [TestMethod]
        public void GetPathAhead_EndsAtTheNextStation()
        {
            var path = GetPathAhead(CreateData(), new PathRequest("331", "Hiawatha", "Eastbound", TrackLat, -87.955, "mke"));

            Assert.AreEqual(-87.8, path[^1][1], 1e-6);
            Assert.AreEqual(TrackLat, path[^1][0], 1e-6);
        }

        [TestMethod]
        public void GetPathAhead_IgnoresANextStationBehindTheTrain()
        {
            var path = GetPathAhead(CreateData(), new PathRequest("331", "Hiawatha", "Eastbound", TrackLat, -87.7, "MKE"));

            Assert.AreEqual(MaxPathMiles, PathMiles(path), 0.05);
        }

        [TestMethod]
        public void GetPathAhead_EndsAtTheEndOfTheTrack()
        {
            var path = GetPathAhead(CreateData(), new PathRequest("331", "Hiawatha", "Eastbound", TrackLat, -87.05, null));

            Assert.AreEqual(-87.0, path[^1][1], 1e-6);
            Assert.IsTrue(PathMiles(path) < 3);
        }

        [TestMethod]
        public void GetPathAhead_UsesTheTrainNumbersTrack()
        {
            var path = GetPathAhead(CreateData(), new PathRequest("330", "Hiawatha", "Unknown", TrackLat, -87.5, null));

            Assert.IsTrue(path[^1][1] < path[0][1], "Train 330 runs west.");
        }

        [TestMethod]
        public void GetPathAhead_FallsBackToTheRoute_AndPicksTheDirectionFromTheHeading()
        {
            var data = CreateData();

            var westbound = GetPathAhead(data, new PathRequest("9999", "Hiawatha", "Westbound", TrackLat, -87.5, null));
            var eastbound = GetPathAhead(data, new PathRequest("9999", "Hiawatha", "Eastbound", TrackLat, -87.5, null));

            Assert.IsTrue(westbound[^1][1] < westbound[0][1]);
            Assert.IsTrue(eastbound[^1][1] > eastbound[0][1]);
        }

        [TestMethod]
        public void GetPathAhead_IsEmpty_WhenNoTrackIsNear()
        {
            var path = GetPathAhead(CreateData(), new PathRequest("331", "Hiawatha", "Eastbound", TrackLat + 0.5, -87.5, null));

            Assert.AreEqual(0, path.Count);
        }

        [TestMethod]
        public void GetPathAhead_IsEmpty_WhenTheTrainAndRouteAreUnknown()
        {
            var path = GetPathAhead(CreateData(), new PathRequest("9999", "Coast Starlight", "Eastbound", TrackLat, -87.5, null));

            Assert.AreEqual(0, path.Count);
        }

        [TestMethod]
        public void GetPathAhead_IsEmpty_BeforeTheScheduleIsLoaded()
        {
            var path = GetPathAhead(AmtrakGtfsData.Empty, new PathRequest("331", "Hiawatha", "Eastbound", TrackLat, -87.5, null));

            Assert.AreEqual(0, path.Count);
        }
    }
}
