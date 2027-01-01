using Web.Server.Entities;

namespace Web.ServerTests.Services
{
    /// <summary>Beacons at their real positions, for tests that follow the real track.</summary>
    internal static class TestBeacons
    {
        public const int Cn = 1;
        public const int Cpkc = 2;
        public const int Wsor = 3;
        public const int Up = 4;

        private static readonly Dictionary<int, string> Railroads = new() { [Cn] = "CN", [Cpkc] = "CPKC", [Wsor] = "WSOR", [Up] = "UP" };

        private static readonly (string Name, int Railroad, int Subdivision, double Latitude, double Longitude)[] Rows =
        [
            ("Oshkosh", Cn, 11, 43.993642, -88.536657),
            ("Dale", Cn, 11, 44.273383, -88.681346),
            ("Waupaca", Cn, 11, 44.362274, -89.077956),
            ("Amherst", Cn, 11, 44.449516, -89.287634),
            ("Junction City", Cn, 12, 44.589494, -89.761417),
            ("Hewitt", Cn, 12, 44.645287, -90.100792),
            ("Junction City", Cn, 13, 44.589494, -89.761417),
            ("Mosinee", Cn, 13, 44.804505, -89.680821),
            ("Waukesha", Cn, 14, 43.009341, -88.225405),
            ("Sussex", Cn, 14, 43.159517, -88.200492),
            ("Rugby Jct", Cn, 14, 43.280951, -88.214687),
            ("Allenton", Cn, 14, 43.420982, -88.342148),
            ("Lomira", Cn, 14, 43.579542, -88.442056),
            ("Fond du Lac", Cn, 14, 43.777183, -88.456287),
            ("Sturtevant", Cpkc, 21, 42.698148, -87.905662),
            ("Wauwatosa", Cpkc, 22, 43.049156, -88.009136),
            ("Oconomowoc", Cpkc, 22, 43.109422, -88.499241),
            ("Columbus", Cpkc, 22, 43.340669, -89.012009),
            ("Rugby Jct", Wsor, 31, 43.277704, -88.211869),
            ("West Slinger", Wsor, 31, 43.325364, -88.336067),
            ("Eagle", Wsor, 32, 42.878242, -88.478269),
            ("Sussex", Up, 41, 43.137439, -88.209657),
        ];

        private static readonly List<string> Names = Rows.Select(r => r.Name).Distinct().ToList();

        public static int Id(string name) => Names.IndexOf(name) is var index and >= 0 ? index + 1 : throw new ArgumentException(name);

        public static List<BeaconRailroad> All()
        {
            var railroads = Railroads.ToDictionary(r => r.Key, r => new Railroad { ID = r.Key, Name = r.Value });
            var subdivisions = Rows.DistinctBy(r => r.Subdivision).ToDictionary(r => r.Subdivision, r => new Subdivision
            {
                ID = r.Subdivision, Name = $"Sub {r.Subdivision}", RailroadID = r.Railroad, Railroad = railroads[r.Railroad]
            });
            var beacons = Names.ToDictionary(name => name, name => new Beacon { ID = Id(name), Name = name });
            return Rows.Select(r => new BeaconRailroad
            {
                BeaconID = Id(r.Name),
                Beacon = beacons[r.Name],
                SubdivisionID = r.Subdivision,
                Subdivision = subdivisions[r.Subdivision],
                Latitude = r.Latitude,
                Longitude = r.Longitude
            }).ToList();
        }
    }
}
