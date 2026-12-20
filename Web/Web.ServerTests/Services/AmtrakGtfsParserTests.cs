using System.IO.Compression;
using System.Text;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class AmtrakGtfsParserTests
    {
        private static readonly DateTime LoadedAt = new(2026, 12, 20, 6, 0, 0, DateTimeKind.Utc);

        private static MemoryStream CreateZip(Dictionary<string, string> files)
        {
            var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (name, content) in files)
                {
                    var entry = archive.CreateEntry(name);
                    using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                    writer.Write(content);
                }
            }

            stream.Position = 0;
            return stream;
        }

        private static Dictionary<string, string> SampleFiles() => new()
        {
            ["routes.txt"] = """
                route_id,agency_id,route_short_name,route_long_name,route_type
                54,51,,Hiawatha Service,2
                75,51,,Empire Builder,2
                900,117,,Amtrak Thruway Connecting Service,3
                """,
            ["trips.txt"] = """
                route_id,service_id,trip_id,trip_short_name,direction_id,shape_id,trip_headsign
                54,1,100,330,1,20,"Chicago, IL"
                54,2,101,330,1,20,Chicago
                54,1,102,331,0,19,Milwaukee
                75,1,103,7,0,184,Seattle
                900,1,104,5316,0,999,Bus
                """,
            // Points out of order, to show they are sorted by sequence.
            ["shapes.txt"] = """
                shape_id,shape_pt_lat,shape_pt_lon,shape_pt_sequence
                20,43.0,-88.0,1
                20,42.0,-87.6,3
                20,42.5,-87.8,2
                19,42.0,-87.6,1
                19,43.0,-88.0,2
                184,41.87,-87.63,1
                184,41.90,-87.70,2
                999,44.0,-89.0,1
                999,44.1,-89.1,2
                """,
            ["stops.txt"] = """
                stop_id,stop_code,stop_name,stop_url,stop_timezone,stop_lat,stop_lon
                MKE,MKE,Milwaukee,https://www.amtrak.com/stations/mke,America/Chicago,43.034518,-87.917104
                CHI,CHI,"Chicago, Union Station",https://www.amtrak.com/stations/chi,America/Chicago,41.878662,-87.640035
                """,
        };

        [TestMethod]
        public void Parse_ReadsTrackLinesTrainNumbersRoutesAndStations()
        {
            using var zip = CreateZip(SampleFiles());

            var data = AmtrakGtfsParser.Parse(zip, LoadedAt);

            Assert.AreEqual(LoadedAt, data.LoadedAtUtc);
            CollectionAssert.AreEquivalent(new[] { "19", "20", "184" }, data.Shapes.Keys.ToArray());
            CollectionAssert.AreEqual(new[] { "20" }, data.ShapeIdsByTrainNumber["330"].ToArray());
            CollectionAssert.AreEqual(new[] { "19" }, data.ShapeIdsByTrainNumber["331"].ToArray());
            CollectionAssert.AreEqual(new[] { "19", "20" }, data.ShapeIdsByRouteName["hiawatha service"].ToArray());

            var shape = data.Shapes["20"];
            CollectionAssert.AreEqual(new[] { 43.0, 42.5, 42.0 }, shape.Latitudes);
            Assert.AreEqual(0, shape.CumulativeMiles[0]);
            Assert.IsTrue(shape.LengthMiles > 70 && shape.LengthMiles < 80, $"Length was {shape.LengthMiles}.");

            Assert.AreEqual(new GeoPoint(43.034518, -87.917104), data.Stations["mke"]);
            Assert.AreEqual(new GeoPoint(41.878662, -87.640035), data.Stations["CHI"], "A quoted name with a comma does not shift the columns.");
        }

        [TestMethod]
        public void Parse_LeavesOutBusRoutes()
        {
            using var zip = CreateZip(SampleFiles());

            var data = AmtrakGtfsParser.Parse(zip, LoadedAt);

            Assert.IsFalse(data.Shapes.ContainsKey("999"));
            Assert.IsFalse(data.ShapeIdsByTrainNumber.ContainsKey("5316"));
            Assert.IsFalse(data.ShapeIdsByRouteName.ContainsKey("Amtrak Thruway Connecting Service"));
        }

        [TestMethod]
        public void Parse_ReturnsEmptyData_WhenFilesAreMissing()
        {
            using var zip = CreateZip(new Dictionary<string, string> { ["agency.txt"] = "agency_id\n51\n" });

            var data = AmtrakGtfsParser.Parse(zip, LoadedAt);

            Assert.IsTrue(data.IsEmpty);
        }
    }
}
