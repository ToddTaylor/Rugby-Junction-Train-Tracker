using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class DirectionServiceTests
    {
        private static readonly Lazy<BeaconNeighborMap> Map = new(() => BeaconNeighborMap.Build(TestBeacons.All(), TrackNetwork.LoadAll()));

        private static BeaconRailroad Row(string beacon, int subdivision, TimetableDirection timetable = TimetableDirection.NorthSouth)
        {
            var row = TestBeacons.All().Single(b => b.Beacon!.Name == beacon && b.SubdivisionID == subdivision);
            row.Subdivision.TimetableDirection = timetable;
            return row;
        }

        // Subdivisions 11 to 14 are CN Neenah, Superior, Valley and Waukesha.
        [TestMethod]
        [DataRow("north", "Waukesha", 14, "Sussex", 14, "N", 9)]
        [DataRow("curve", "Lomira", 14, "Allenton", 14, "S", 151)]
        // The track runs west, and the timetable still says north.
        [DataRow("west", "Junction City", 12, "Hewitt", 12, "N", 289)]
        [DataRow("west, other subdivision", "Amherst", 11, "Junction City", 12, "N", 282)]
        [DataRow("east", "Hewitt", 12, "Junction City", 12, "S", 102)]
        // Hewitt is south of Mosinee, but the train turned north onto the Superior Sub at Junction City.
        [DataRow("turns at a beacon that did not hear it", "Mosinee", 13, "Hewitt", 12, "N", 289)]
        // Allenton and Rugby Jct did not hear it.
        [DataRow("missed beacons", "Sussex", 14, "Lomira", 14, "N", 358)]
        public void GetMovement_GivesTheTimetableDirection_AndTheBearingOfTheTrack(
            string _, string from, int fromSubdivision, string to, int toSubdivision, string direction, int heading)
        {
            var movement = DirectionService.GetMovement(Row(from, fromSubdivision), Row(to, toSubdivision), Map.Value)!;

            Assert.AreEqual(direction, movement.Direction);
            Assert.IsTrue(GeoMath.AngleBetween(heading, movement.Heading) <= 12, $"Heading {movement.Heading}");
        }

        [TestMethod]
        [DataRow("Wauwatosa", "Oconomowoc", "W", 286)]
        [DataRow("Columbus", "Oconomowoc", "E", 106)]
        public void GetMovement_OnAnEastWestSubdivision(string from, string to, string direction, int heading)
        {
            var movement = DirectionService.GetMovement(Row(from, 22), Row(to, 22, TimetableDirection.EastWest), Map.Value)!;

            Assert.AreEqual(direction, movement.Direction);
            Assert.IsTrue(GeoMath.AngleBetween(heading, movement.Heading) <= 12, $"Heading {movement.Heading}");
        }

        [TestMethod]
        public void GetMovement_UsesTheSubdivisionTheTrainArrivedOn()
        {
            var movement = DirectionService.GetMovement(Row("Sturtevant", 21), Row("Wauwatosa", 22, TimetableDirection.EastWest), Map.Value)!;

            Assert.AreEqual("W", movement.Direction);
        }

        [TestMethod]
        public void GetMovement_FromAnotherRailroadsTrack_FollowsTheTrackAtTheBeacon()
        {
            // CN Waukesha to WSOR Eagle: no WSOR track joins them, and Eagle has no other WSOR beacon near it.
            var (from, to) = (Row("Waukesha", 14), Row("Eagle", 32));
            var eagle = new RailroadBeacon(TestBeacons.Wsor, to.BeaconID);
            var straight = GeoMath.BearingDegrees(from.Latitude, from.Longitude, to.Latitude, to.Longitude);

            var movement = DirectionService.GetMovement(from, to, Map.Value)!;

            Assert.AreEqual("S", movement.Direction);
            Assert.AreEqual(Map.Value.GetTrackHeading(eagle, straight)!.Value, movement.Heading, 0.51);
        }

        [TestMethod]
        public void GetMovement_WithoutTrack_PointsStraightFromThePreviousBeacon()
        {
            var (from, to) = (Row("Hewitt", 12), Row("Junction City", 12));

            var movement = DirectionService.GetMovement(from, to, BeaconNeighborMap.Empty)!;

            Assert.AreEqual("S", movement.Direction);
            Assert.AreEqual(103, movement.Heading, 2);
        }

        [TestMethod]
        public void GetMovement_AtTheSamePlace_IsUnknown()
        {
            Assert.IsNull(DirectionService.GetMovement(Row("Junction City", 12), Row("Junction City", 13), BeaconNeighborMap.Empty));
        }

        [TestMethod]
        [DataRow(289, "N", 289d)]
        [DataRow(null, "NW", 315d)]
        [DataRow(null, null, null)]
        public void GetHeading_FallsBackToTheCompassDirectionOfAnOlderPin(int? heading, string? direction, double? expected)
        {
            Assert.AreEqual(expected, DirectionService.GetHeading(new MapPin { Heading = heading, Direction = direction }));
        }
    }
}
