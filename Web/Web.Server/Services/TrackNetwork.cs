using System.Reflection;
using System.Text.Json;

namespace Web.Server.Services
{
    /// <summary>A point on a track line.</summary>
    public readonly record struct TrackPoint(double Latitude, double Longitude);

    /// <summary>A stretch of track and its length along the rails.</summary>
    public sealed record TrackPath(IReadOnlyList<TrackPoint> Points, double Miles);

    /// <summary>
    /// One railroad's own track as a graph, built from the same rail-lines GeoJSON that the map draws. Lines join
    /// where they share a point.
    /// </summary>
    public sealed class TrackNetwork
    {
        private const string ResourceName = "rail-lines-wi.geojson";
        private static readonly string[] OwnerFields = ["RROWNER1", "RROWNER2", "RROWNER3"];

        private readonly List<TrackPoint> _points = [];
        private readonly List<List<(int Node, double Miles)>> _edges = [];

        private TrackNetwork()
        {
        }

        /// <summary>The track of each owner code, such as CN, in the map's rail-lines file.</summary>
        public static IReadOnlyDictionary<string, TrackNetwork> LoadAll()
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"The embedded track file {ResourceName} is missing.");
            return Parse(stream);
        }

        public static IReadOnlyDictionary<string, TrackNetwork> Parse(Stream geoJson)
        {
            using var document = JsonDocument.Parse(geoJson);
            var networks = new Dictionary<string, TrackNetwork>(StringComparer.OrdinalIgnoreCase);
            var nodes = new Dictionary<TrackNetwork, Dictionary<TrackPoint, int>>();

            foreach (var feature in document.RootElement.GetProperty("features").EnumerateArray())
            {
                var lines = ReadLines(feature.GetProperty("geometry"));
                foreach (var owner in ReadOwners(feature.GetProperty("properties")))
                {
                    if (!networks.TryGetValue(owner, out var network))
                    {
                        networks[owner] = network = new TrackNetwork();
                        nodes[network] = [];
                    }

                    foreach (var line in lines)
                    {
                        network.AddLine(line, nodes[network]);
                    }
                }
            }

            return networks;
        }

        public TrackPoint this[int node] => _points[node];

        /// <summary>The nearest track point to a location, or null when none is within the given distance.</summary>
        public int? FindNearest(double latitude, double longitude, double maxMiles)
        {
            int? nearest = null;
            var best = maxMiles;
            for (var node = 0; node < _points.Count; node++)
            {
                // Skips the trigonometry for points that are clearly too far north or south.
                if (Math.Abs(_points[node].Latitude - latitude) * 69 > best)
                {
                    continue;
                }

                var miles = GeoMath.DistanceMiles(latitude, longitude, _points[node].Latitude, _points[node].Longitude);
                if (miles <= best)
                {
                    best = miles;
                    nearest = node;
                }
            }

            return nearest;
        }

        /// <summary>The shortest routes along the track from one node to each of the others that can be reached.</summary>
        public IReadOnlyDictionary<int, IReadOnlyList<int>> FindRoutes(int from, IReadOnlyCollection<int> destinations)
        {
            var miles = new Dictionary<int, double> { [from] = 0 };
            var previous = new Dictionary<int, int>();
            var finished = new HashSet<int>();
            var remaining = destinations.Where(d => d != from).ToHashSet();
            var queue = new PriorityQueue<int, double>();
            queue.Enqueue(from, 0);

            while (remaining.Count > 0 && queue.TryDequeue(out var node, out _))
            {
                if (!finished.Add(node))
                {
                    continue;
                }

                remaining.Remove(node);

                foreach (var (next, length) in _edges[node])
                {
                    var total = miles[node] + length;
                    if (!miles.TryGetValue(next, out var known) || total < known)
                    {
                        miles[next] = total;
                        previous[next] = node;
                        queue.Enqueue(next, total);
                    }
                }
            }

            var routes = new Dictionary<int, IReadOnlyList<int>>();
            foreach (var destination in destinations.Where(d => d != from && finished.Contains(d)))
            {
                var route = new List<int> { destination };
                while (route[^1] != from)
                {
                    route.Add(previous[route[^1]]);
                }

                route.Reverse();
                routes[destination] = route;
            }

            return routes;
        }

        /// <summary>
        /// Follows the track away from a node for a few miles, keeping as straight as it can at each switch, for a
        /// train with no beacon ahead. Returns null when the track does not go that way.
        /// </summary>
        /// <param name="from">The node to start at.</param>
        /// <param name="bearing">The compass bearing the train leaves on.</param>
        /// <param name="excluded">Nodes the train came over, which it does not go back to.</param>
        /// <param name="maxMiles">How far to follow the track.</param>
        public TrackPath? FollowAhead(int from, double bearing, IEnumerable<int> excluded, double maxMiles)
        {
            var visited = excluded.ToHashSet();
            visited.Add(from);
            var route = new List<int> { from };
            var miles = 0d;

            while (miles < maxMiles)
            {
                var node = route[^1];
                var ahead = _edges[node]
                    .Where(edge => !visited.Contains(edge.Node))
                    .Select(edge => (edge.Node, edge.Miles, Turn: GeoMath.AngleBetween(Bearing(node, edge.Node), bearing)))
                    .Where(edge => edge.Turn < 90)
                    .OrderBy(edge => edge.Turn)
                    .ToList();
                if (ahead.Count == 0)
                {
                    break;
                }

                bearing = Bearing(node, ahead[0].Node);
                miles += ahead[0].Miles;
                route.Add(ahead[0].Node);
                visited.Add(ahead[0].Node);
            }

            return route.Count > 1 ? ToPath(route) : null;
        }

        public TrackPath ToPath(IReadOnlyList<int> route)
        {
            var miles = 0d;
            for (var i = 1; i < route.Count; i++)
            {
                miles += DistanceMiles(_points[route[i - 1]], _points[route[i]]);
            }

            return new TrackPath([.. route.Select(node => _points[node])], miles);
        }

        public double Bearing(int from, int to) => GeoMath.BearingDegrees(
            _points[from].Latitude, _points[from].Longitude, _points[to].Latitude, _points[to].Longitude);

        private static double DistanceMiles(TrackPoint a, TrackPoint b) =>
            GeoMath.DistanceMiles(a.Latitude, a.Longitude, b.Latitude, b.Longitude);

        private void AddLine(IReadOnlyList<TrackPoint> line, Dictionary<TrackPoint, int> nodes)
        {
            int? last = null;
            foreach (var point in line)
            {
                if (!nodes.TryGetValue(point, out var node))
                {
                    nodes[point] = node = _points.Count;
                    _points.Add(point);
                    _edges.Add([]);
                }

                if (last is int previous && previous != node)
                {
                    var miles = DistanceMiles(_points[previous], point);
                    _edges[previous].Add((node, miles));
                    _edges[node].Add((previous, miles));
                }

                last = node;
            }
        }

        private static List<string> ReadOwners(JsonElement properties) =>
            OwnerFields
                .Select(field => properties.ValueKind == JsonValueKind.Object
                    && properties.TryGetProperty(field, out var value)
                    && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty)
                .Where(owner => owner.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        private static List<List<TrackPoint>> ReadLines(JsonElement geometry)
        {
            var coordinates = geometry.GetProperty("coordinates");
            return geometry.GetProperty("type").GetString() switch
            {
                "LineString" => [ReadLine(coordinates)],
                "MultiLineString" => coordinates.EnumerateArray().Select(ReadLine).ToList(),
                _ => []
            };
        }

        private static List<TrackPoint> ReadLine(JsonElement line) =>
            line.EnumerateArray().Select(point => new TrackPoint(point[1].GetDouble(), point[0].GetDouble())).ToList();
    }
}
