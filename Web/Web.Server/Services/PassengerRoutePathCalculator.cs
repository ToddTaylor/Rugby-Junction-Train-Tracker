namespace Web.Server.Services
{
    /// <summary>
    /// Finds the track a passenger train is on and returns the stretch of it ahead of the train,
    /// so the map can move the pin along the track between position reports.
    /// </summary>
    public static class PassengerRoutePathCalculator
    {
        /// <summary>
        /// How far ahead of the train the path reaches. A train at 125 mph covers about 21 miles in the
        /// map's longest estimate (10 minutes), so the path never runs out before the estimate stops.
        /// </summary>
        public const double MaxPathMiles = 25;

        /// <summary>A reported position farther than this from every candidate track is not snapped to one.</summary>
        public const double MaxSnapMeters = 2000;

        /// <summary>A next station farther than this from the track is not used to end the path.</summary>
        public const double MaxStationSnapMeters = 1500;

        public sealed record PathRequest(
            string TrainNum,
            string RouteName,
            string Heading,
            double Latitude,
            double Longitude,
            string? NextStationCode);

        /// <summary>
        /// The track ahead of the train as [latitude, longitude] pairs. The first pair is the reported
        /// position moved onto the track. The path ends after <see cref="MaxPathMiles"/>, at the end of the
        /// track line, or at the train's next station, whichever comes first. Empty when no track is near.
        /// </summary>
        public static IReadOnlyList<double[]> GetPathAhead(AmtrakGtfsData data, PathRequest request)
        {
            if (data.IsEmpty)
            {
                return [];
            }

            var match = FindTrack(data, request);
            if (match == null)
            {
                return [];
            }

            var (shape, start) = match.Value;
            var endAlong = Math.Min(start.AlongMiles + MaxPathMiles, shape.LengthMiles);

            if (!string.IsNullOrWhiteSpace(request.NextStationCode)
                && data.Stations.TryGetValue(request.NextStationCode.Trim(), out var station))
            {
                var stationAlong = FindStationAhead(shape, station, start, endAlong);
                if (stationAlong.HasValue)
                {
                    endAlong = Math.Min(endAlong, stationAlong.Value);
                }
            }

            return BuildPath(shape, start, endAlong);
        }

        private static (RouteShape Shape, Projection Start)? FindTrack(AmtrakGtfsData data, PathRequest request)
        {
            var headingBearing = GeoMath.BearingFromHeading(request.Heading);
            (RouteShape Shape, Projection Start, bool WrongWay)? best = null;

            foreach (var shape in CandidateShapes(data, request))
            {
                var projection = Project(shape, request.Latitude, request.Longitude, 0, shape.Count - 2);
                if (projection.DistanceMeters > MaxSnapMeters)
                {
                    continue;
                }

                // A train number runs one way, but a route has a track line for each direction laid over the
                // same rails. The reported heading picks the one the train is moving along.
                var wrongWay = headingBearing.HasValue
                    && GeoMath.AngleBetween(projection.BearingDegrees, headingBearing.Value) > 90;

                if (best == null
                    || (best.Value.WrongWay && !wrongWay)
                    || (best.Value.WrongWay == wrongWay && projection.DistanceMeters < best.Value.Start.DistanceMeters))
                {
                    best = (shape, projection, wrongWay);
                }
            }

            return best.HasValue ? (best.Value.Shape, best.Value.Start) : null;
        }

        private static IEnumerable<RouteShape> CandidateShapes(AmtrakGtfsData data, PathRequest request)
        {
            IEnumerable<string> ids = [];

            if (data.ShapeIdsByTrainNumber.TryGetValue(request.TrainNum.Trim(), out var byNumber))
            {
                ids = byNumber;
            }
            else if (!string.IsNullOrWhiteSpace(request.RouteName))
            {
                // A train number missing from the schedule (an extra or a renumbered train) still runs on its
                // route's track. Amtraker shortens some route names ("Hiawatha" for "Hiawatha Service").
                var routeName = request.RouteName.Trim();
                ids = data.ShapeIdsByRouteName
                    .Where(r => r.Key.Equals(routeName, StringComparison.OrdinalIgnoreCase)
                        || r.Key.Contains(routeName, StringComparison.OrdinalIgnoreCase)
                        || routeName.Contains(r.Key, StringComparison.OrdinalIgnoreCase))
                    .SelectMany(r => r.Value)
                    .Distinct();
            }

            foreach (var id in ids)
            {
                if (data.Shapes.TryGetValue(id, out var shape) && shape.Count >= 2)
                {
                    yield return shape;
                }
            }
        }

        private static double? FindStationAhead(RouteShape shape, GeoPoint station, Projection start, double endAlong)
        {
            var lastSegment = start.Segment;
            while (lastSegment < shape.Count - 2 && shape.CumulativeMiles[lastSegment + 1] < endAlong)
            {
                lastSegment++;
            }

            var projection = Project(shape, station.Latitude, station.Longitude, start.Segment, lastSegment);
            if (projection.DistanceMeters > MaxStationSnapMeters || projection.AlongMiles < start.AlongMiles)
            {
                return null;
            }

            return projection.AlongMiles;
        }

        private static IReadOnlyList<double[]> BuildPath(RouteShape shape, Projection start, double endAlong)
        {
            var path = new List<double[]> { Point(start.Latitude, start.Longitude) };

            for (var i = start.Segment + 1; i < shape.Count && shape.CumulativeMiles[i] < endAlong; i++)
            {
                if (shape.CumulativeMiles[i] > start.AlongMiles)
                {
                    path.Add(Point(shape.Latitudes[i], shape.Longitudes[i]));
                }
            }

            if (endAlong > start.AlongMiles)
            {
                var (lat, lon) = PointAt(shape, endAlong);
                path.Add(Point(lat, lon));
            }

            return path;
        }

        private static (double Lat, double Lon) PointAt(RouteShape shape, double along)
        {
            var miles = shape.CumulativeMiles;
            var index = Array.BinarySearch(miles, along);
            if (index >= 0)
            {
                return (shape.Latitudes[index], shape.Longitudes[index]);
            }

            var next = ~index;
            if (next <= 0)
            {
                return (shape.Latitudes[0], shape.Longitudes[0]);
            }

            if (next >= shape.Count)
            {
                return (shape.Latitudes[^1], shape.Longitudes[^1]);
            }

            var previous = next - 1;
            var span = miles[next] - miles[previous];
            var t = span == 0 ? 0 : (along - miles[previous]) / span;
            return (
                shape.Latitudes[previous] + t * (shape.Latitudes[next] - shape.Latitudes[previous]),
                shape.Longitudes[previous] + t * (shape.Longitudes[next] - shape.Longitudes[previous]));
        }

        private static Projection Project(RouteShape shape, double lat, double lon, int firstSegment, int lastSegment)
        {
            var best = new Projection(0, 0, double.MaxValue, 0, lat, lon, 0);

            for (var i = Math.Max(0, firstSegment); i <= Math.Min(lastSegment, shape.Count - 2); i++)
            {
                var (t, distance, bearing) = GeoMath.ProjectOntoSegment(
                    lat, lon,
                    shape.Latitudes[i], shape.Longitudes[i],
                    shape.Latitudes[i + 1], shape.Longitudes[i + 1]);

                if (distance < best.DistanceMeters)
                {
                    best = new Projection(
                        i,
                        t,
                        distance,
                        bearing,
                        shape.Latitudes[i] + t * (shape.Latitudes[i + 1] - shape.Latitudes[i]),
                        shape.Longitudes[i] + t * (shape.Longitudes[i + 1] - shape.Longitudes[i]),
                        shape.CumulativeMiles[i] + t * (shape.CumulativeMiles[i + 1] - shape.CumulativeMiles[i]));
                }
            }

            return best;
        }

        private static double[] Point(double lat, double lon) => [Math.Round(lat, 6), Math.Round(lon, 6)];

        private readonly record struct Projection(
            int Segment,
            double T,
            double DistanceMeters,
            double BearingDegrees,
            double Latitude,
            double Longitude,
            double AlongMiles);
    }
}
