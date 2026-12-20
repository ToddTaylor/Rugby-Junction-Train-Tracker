namespace Web.Server.Services
{
    /// <summary>
    /// The parts of Amtrak's published GTFS schedule that the map needs to move passenger trains along
    /// the track: each route's track line (shape), which shapes a train number runs on, and station locations.
    /// </summary>
    public sealed class AmtrakGtfsData
    {
        public static readonly AmtrakGtfsData Empty = new(
            new Dictionary<string, RouteShape>(),
            new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, GeoPoint>(),
            DateTime.MinValue);

        public AmtrakGtfsData(
            IReadOnlyDictionary<string, RouteShape> shapes,
            IReadOnlyDictionary<string, IReadOnlyList<string>> shapeIdsByTrainNumber,
            IReadOnlyDictionary<string, IReadOnlyList<string>> shapeIdsByRouteName,
            IReadOnlyDictionary<string, GeoPoint> stations,
            DateTime loadedAtUtc)
        {
            Shapes = shapes;
            ShapeIdsByTrainNumber = shapeIdsByTrainNumber;
            ShapeIdsByRouteName = shapeIdsByRouteName;
            Stations = stations;
            LoadedAtUtc = loadedAtUtc;
        }

        /// <summary>Track lines by GTFS shape_id. Points run in the direction the train travels.</summary>
        public IReadOnlyDictionary<string, RouteShape> Shapes { get; }

        /// <summary>Shape ids by train number (GTFS trip_short_name), such as "7" or "333".</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> ShapeIdsByTrainNumber { get; }

        /// <summary>Shape ids by route name (GTFS route_long_name), such as "Hiawatha Service". Keys ignore case.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> ShapeIdsByRouteName { get; }

        /// <summary>Station locations by station code (GTFS stop_id), such as "MKE". Keys ignore case.</summary>
        public IReadOnlyDictionary<string, GeoPoint> Stations { get; }

        public DateTime LoadedAtUtc { get; }

        public bool IsEmpty => Shapes.Count == 0;
    }

    public readonly record struct GeoPoint(double Latitude, double Longitude);

    /// <summary>
    /// One track line. <see cref="CumulativeMiles"/>[i] is the distance along the line from its first point to point i.
    /// </summary>
    public sealed class RouteShape
    {
        public RouteShape(string shapeId, double[] latitudes, double[] longitudes)
        {
            if (latitudes.Length != longitudes.Length)
            {
                throw new ArgumentException("Latitude and longitude counts differ.");
            }

            ShapeId = shapeId;
            Latitudes = latitudes;
            Longitudes = longitudes;
            CumulativeMiles = new double[latitudes.Length];
            for (var i = 1; i < latitudes.Length; i++)
            {
                CumulativeMiles[i] = CumulativeMiles[i - 1]
                    + GeoMath.DistanceMiles(latitudes[i - 1], longitudes[i - 1], latitudes[i], longitudes[i]);
            }
        }

        public string ShapeId { get; }
        public double[] Latitudes { get; }
        public double[] Longitudes { get; }
        public double[] CumulativeMiles { get; }
        public int Count => Latitudes.Length;
        public double LengthMiles => Count == 0 ? 0 : CumulativeMiles[^1];
    }
}
