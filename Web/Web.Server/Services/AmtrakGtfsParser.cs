using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Web.Server.Services
{
    /// <summary>
    /// Reads the track lines, train numbers and stations out of Amtrak's GTFS schedule zip.
    /// Bus routes (Thruway) are left out, since their shapes follow roads, not track.
    /// </summary>
    public static class AmtrakGtfsParser
    {
        private const int BusRouteType = 3;

        public static AmtrakGtfsData Parse(Stream zipStream, DateTime loadedAtUtc)
        {
            using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);

            var routes = new Dictionary<string, (string Name, int Type)>(StringComparer.Ordinal);
            foreach (var row in ReadTable(archive, "routes.txt"))
            {
                var routeId = row.Get("route_id");
                if (string.IsNullOrEmpty(routeId))
                {
                    continue;
                }

                var name = row.Get("route_long_name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = row.Get("route_short_name");
                }

                routes[routeId] = (name?.Trim() ?? string.Empty,
                    int.TryParse(row.Get("route_type"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var type) ? type : -1);
            }

            var shapeIdsByTrainNumber = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var shapeIdsByRouteName = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var usedShapeIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (var row in ReadTable(archive, "trips.txt"))
            {
                var shapeId = row.Get("shape_id");
                var routeId = row.Get("route_id");
                if (string.IsNullOrEmpty(shapeId) || routeId == null || !routes.TryGetValue(routeId, out var route) || route.Type == BusRouteType)
                {
                    continue;
                }

                usedShapeIds.Add(shapeId);

                var trainNumber = row.Get("trip_short_name")?.Trim();
                if (!string.IsNullOrEmpty(trainNumber))
                {
                    AddToSet(shapeIdsByTrainNumber, trainNumber, shapeId);
                }

                if (!string.IsNullOrEmpty(route.Name))
                {
                    AddToSet(shapeIdsByRouteName, route.Name, shapeId);
                }
            }

            var points = new Dictionary<string, List<(int Sequence, double Lat, double Lon)>>(StringComparer.Ordinal);
            foreach (var row in ReadTable(archive, "shapes.txt"))
            {
                var shapeId = row.Get("shape_id");
                if (shapeId == null || !usedShapeIds.Contains(shapeId)
                    || !TryParseDouble(row.Get("shape_pt_lat"), out var lat)
                    || !TryParseDouble(row.Get("shape_pt_lon"), out var lon)
                    || !int.TryParse(row.Get("shape_pt_sequence"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence))
                {
                    continue;
                }

                if (!points.TryGetValue(shapeId, out var list))
                {
                    list = [];
                    points[shapeId] = list;
                }

                list.Add((sequence, lat, lon));
            }

            var shapes = new Dictionary<string, RouteShape>(StringComparer.Ordinal);
            foreach (var (shapeId, list) in points)
            {
                if (list.Count < 2)
                {
                    continue;
                }

                list.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
                shapes[shapeId] = new RouteShape(
                    shapeId,
                    list.Select(p => p.Lat).ToArray(),
                    list.Select(p => p.Lon).ToArray());
            }

            var stations = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in ReadTable(archive, "stops.txt"))
            {
                var stopId = row.Get("stop_id")?.Trim();
                if (!string.IsNullOrEmpty(stopId)
                    && TryParseDouble(row.Get("stop_lat"), out var lat)
                    && TryParseDouble(row.Get("stop_lon"), out var lon))
                {
                    stations[stopId] = new GeoPoint(lat, lon);
                }
            }

            return new AmtrakGtfsData(
                shapes,
                ToReadOnly(shapeIdsByTrainNumber, shapes),
                ToReadOnly(shapeIdsByRouteName, shapes),
                stations,
                loadedAtUtc);
        }

        private static void AddToSet(Dictionary<string, HashSet<string>> map, string key, string value)
        {
            if (!map.TryGetValue(key, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                map[key] = set;
            }

            set.Add(value);
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> ToReadOnly(
            Dictionary<string, HashSet<string>> map,
            Dictionary<string, RouteShape> shapes)
        {
            var result = new Dictionary<string, IReadOnlyList<string>>(map.Comparer);
            foreach (var (key, set) in map)
            {
                var ids = set.Where(shapes.ContainsKey).OrderBy(id => id, StringComparer.Ordinal).ToList();
                if (ids.Count > 0)
                {
                    result[key] = ids;
                }
            }

            return result;
        }

        private static bool TryParseDouble(string? value, out double result)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
        }

        private static IEnumerable<CsvRow> ReadTable(ZipArchive archive, string fileName)
        {
            var entry = archive.Entries.FirstOrDefault(e => string.Equals(e.Name, fileName, StringComparison.OrdinalIgnoreCase));
            if (entry == null)
            {
                yield break;
            }

            using var reader = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var headerLine = reader.ReadLine();
            if (headerLine == null)
            {
                yield break;
            }

            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var header = SplitCsvLine(headerLine);
            for (var i = 0; i < header.Count; i++)
            {
                columns[header[i].Trim().TrimStart('\uFEFF')] = i;
            }

            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                yield return new CsvRow(columns, SplitCsvLine(line));
            }
        }

        /// <summary>Splits one CSV line, honoring double-quoted fields and doubled quotes inside them.</summary>
        internal static List<string> SplitCsvLine(string line)
        {
            var fields = new List<string>();
            var field = new StringBuilder();
            var inQuotes = false;

            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
                else if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    fields.Add(field.ToString());
                    field.Clear();
                }
                else
                {
                    field.Append(c);
                }
            }

            fields.Add(field.ToString());
            return fields;
        }

        private readonly struct CsvRow
        {
            private readonly Dictionary<string, int> _columns;
            private readonly List<string> _fields;

            public CsvRow(Dictionary<string, int> columns, List<string> fields)
            {
                _columns = columns;
                _fields = fields;
            }

            public string? Get(string column)
            {
                return _columns.TryGetValue(column, out var index) && index < _fields.Count ? _fields[index] : null;
            }
        }
    }
}
