using Web.Server.Entities;

namespace Web.Server.Services
{
    /// <summary>A beacon as one railroad sees it. A junction beacon has one of these for each railroad.</summary>
    public readonly record struct RailroadBeacon(int RailroadID, int BeaconID);

    /// <summary>The track between two beacons of a railroad that have no other beacon of that railroad between them.</summary>
    public sealed record BeaconSegment(string ID, RailroadBeacon First, RailroadBeacon Second, TrackPath Path)
    {
        public RailroadBeacon Other(RailroadBeacon beacon) => beacon == First ? Second : First;
    }

    /// <summary>Where a train can have gone after a beacon.</summary>
    /// <param name="Segments">The track to each beacon it may reach next. More than one past a junction.</param>
    /// <param name="Ahead">The track leading away, when no beacon is ahead.</param>
    public sealed record OnwardTrack(IReadOnlyList<BeaconSegment> Segments, TrackPath? Ahead);

    /// <summary>How a train reached a beacon.</summary>
    /// <param name="Previous">The location of the last beacon it passed on the way, whether or not that one heard it.</param>
    /// <param name="Heading">The compass bearing of the track where it came in.</param>
    public sealed record BeaconArrival(TrackPoint Previous, double Heading);

    /// <summary>
    /// Which beacons of each railroad are next to each other, worked out by following the railroad's own track. The
    /// subdivision does not matter, as trains run through from one to the next.
    /// </summary>
    public sealed class BeaconNeighborMap
    {
        /// <summary>A beacon farther than this from its railroad's track is left out.</summary>
        public const double MaxMilesFromTrack = 1;

        /// <summary>A route this close to a third beacon goes past it, so its ends are not neighbors.</summary>
        public const double PassingBeaconMiles = 0.3;

        /// <summary>How much track to show past a railroad's last beacon.</summary>
        public const double AheadMiles = 5;

        /// <summary>How much track at a beacon its bearing is measured over.</summary>
        private const double HeadingMiles = 0.5;

        public static readonly BeaconNeighborMap Empty = new([], [], []);

        private readonly Dictionary<RailroadBeacon, (TrackNetwork Track, int Node)> _beacons;
        private readonly Dictionary<string, IReadOnlyList<int>> _routes;
        private readonly Dictionary<RailroadBeacon, List<BeaconSegment>> _segmentsByBeacon = [];

        private BeaconNeighborMap(
            Dictionary<RailroadBeacon, (TrackNetwork, int)> beacons,
            List<BeaconSegment> segments,
            Dictionary<string, IReadOnlyList<int>> routes)
        {
            _beacons = beacons;
            _routes = routes;
            Segments = segments;
            foreach (var beacon in beacons.Keys)
            {
                _segmentsByBeacon[beacon] = segments.Where(s => s.First == beacon || s.Second == beacon).ToList();
            }
        }

        public IReadOnlyList<BeaconSegment> Segments { get; }

        public static BeaconNeighborMap Build(
            IEnumerable<BeaconRailroad> beaconRailroads, IReadOnlyDictionary<string, TrackNetwork> trackByOwner)
        {
            var beacons = new Dictionary<RailroadBeacon, (TrackNetwork Track, int Node)>();
            var segments = new List<BeaconSegment>();
            var routes = new Dictionary<string, IReadOnlyList<int>>();

            foreach (var railroad in beaconRailroads.GroupBy(br => br.Subdivision.Railroad).OrderBy(g => g.Key.ID))
            {
                if (!trackByOwner.TryGetValue(railroad.Key.Name.Trim(), out var track))
                {
                    continue;
                }

                var nodes = new SortedDictionary<int, int>();
                foreach (var row in railroad.OrderBy(br => br.SubdivisionID))
                {
                    if (!nodes.ContainsKey(row.BeaconID)
                        && track.FindNearest(row.Latitude, row.Longitude, MaxMilesFromTrack) is int node)
                    {
                        nodes[row.BeaconID] = node;
                        beacons[new RailroadBeacon(railroad.Key.ID, row.BeaconID)] = (track, node);
                    }
                }

                foreach (var (firstId, firstNode) in nodes)
                {
                    var laterBeacons = nodes.Where(n => n.Key > firstId).ToList();
                    var found = track.FindRoutes(firstNode, laterBeacons.Select(n => n.Value).ToHashSet());

                    foreach (var (secondId, secondNode) in laterBeacons)
                    {
                        var others = nodes.Where(n => n.Key != firstId && n.Key != secondId).Select(n => n.Value).ToList();
                        if (!found.TryGetValue(secondNode, out var route) || PassesAny(track, route, others))
                        {
                            continue;
                        }

                        var id = $"{railroad.Key.ID}:{firstId}-{secondId}";
                        routes[id] = route;
                        segments.Add(new BeaconSegment(
                            id,
                            new RailroadBeacon(railroad.Key.ID, firstId),
                            new RailroadBeacon(railroad.Key.ID, secondId),
                            track.ToPath(route)));
                    }
                }
            }

            return new BeaconNeighborMap(beacons, segments, routes);
        }

        /// <summary>Whether the railroad has another beacon that a train at this one can reach.</summary>
        public bool HasNeighbors(RailroadBeacon beacon) =>
            _segmentsByBeacon.TryGetValue(beacon, out var segments) && segments.Count > 0;

        /// <summary>
        /// Where a train goes after a beacon, or null when that cannot be told. A train is taken to keep going away
        /// from the beacon it was at before. Its heading, a compass bearing, is used only when that beacon is not on
        /// this railroad's track, because a line that winds can leave a beacon the other way.
        /// </summary>
        public OnwardTrack? GetOnward(RailroadBeacon at, RailroadBeacon? cameFrom, double? heading)
        {
            if (!_beacons.TryGetValue(at, out var position))
            {
                return null;
            }

            var behind = cameFrom is RailroadBeacon previous ? FirstSegmentToward(at, previous) : null;
            List<BeaconSegment> onward;
            if (behind != null)
            {
                onward = _segmentsByBeacon[at].Where(segment => segment != behind).ToList();
            }
            else if (heading is double bearing)
            {
                onward = _segmentsByBeacon[at]
                    .Where(segment => GeoMath.AngleBetween(
                        position.Track.Bearing(position.Node, _beacons[segment.Other(at)].Node), bearing) < 90)
                    .ToList();
            }
            else
            {
                return null;
            }

            if (onward.Count > 0)
            {
                return new OnwardTrack(onward, null);
            }

            // No beacon ahead. The track the train came over is excluded, so a train on a line that ends goes nowhere.
            var excluded = behind != null
                ? _routes[behind.ID]
                : _segmentsByBeacon[at].SelectMany(segment => _routes[segment.ID]);
            var ahead = (behind != null ? BearingAwayFrom(behind, at, position) : heading) is double leaving
                ? position.Track.FollowAhead(position.Node, leaving, excluded, AheadMiles)
                : null;
            return new OnwardTrack([], ahead);
        }

        /// <summary>How a train came to a beacon from another one, or null when no track of the railroad joins them.</summary>
        public BeaconArrival? GetArrival(RailroadBeacon at, RailroadBeacon cameFrom)
        {
            if (FirstSegmentToward(at, cameFrom) is not BeaconSegment segment)
            {
                return null;
            }

            var position = _beacons[at];
            var previous = _beacons[segment.Other(at)].Node;
            return new BeaconArrival(
                position.Track[previous],
                BearingAwayFrom(segment, at, position) ?? position.Track.Bearing(previous, position.Node));
        }

        /// <summary>
        /// The compass bearing of the track at a beacon, the way closest to the given bearing. Null when the beacon is
        /// not on its railroad's track or the track does not go that way.
        /// </summary>
        public double? GetTrackHeading(RailroadBeacon at, double bearing)
        {
            if (!_beacons.TryGetValue(at, out var position)
                || position.Track.FollowAhead(position.Node, bearing, [], HeadingMiles) is not TrackPath path)
            {
                return null;
            }

            var (start, end) = (path.Points[0], path.Points[^1]);
            return GeoMath.BearingDegrees(start.Latitude, start.Longitude, end.Latitude, end.Longitude);
        }

        /// <summary>The neighbor a train at one beacon passes first on its way to another, or null when there is no way.</summary>
        public RailroadBeacon? GetNeighborToward(RailroadBeacon at, RailroadBeacon destination) =>
            FirstSegmentToward(at, destination)?.Other(at);

        private BeaconSegment? FirstSegmentToward(RailroadBeacon at, RailroadBeacon destination)
        {
            if (at == destination || !_beacons.ContainsKey(at) || !_beacons.ContainsKey(destination))
            {
                return null;
            }

            // Searched from the destination, so that the step that reaches the beacon is the one a train takes first.
            var finished = new HashSet<RailroadBeacon>();
            var queue = new PriorityQueue<(RailroadBeacon Beacon, BeaconSegment? Via), double>();
            queue.Enqueue((destination, null), 0);
            while (queue.TryDequeue(out var step, out var miles))
            {
                if (step.Beacon == at)
                {
                    return step.Via;
                }

                if (!finished.Add(step.Beacon))
                {
                    continue;
                }

                foreach (var segment in _segmentsByBeacon[step.Beacon])
                {
                    queue.Enqueue((segment.Other(step.Beacon), segment), miles + segment.Path.Miles);
                }
            }

            return null;
        }

        /// <summary>The bearing of a train that arrived over a segment, measured over the last half mile or so.</summary>
        private double? BearingAwayFrom(BeaconSegment segment, RailroadBeacon at, (TrackNetwork Track, int Node) position)
        {
            var route = segment.First == at ? _routes[segment.ID] : _routes[segment.ID].Reverse();
            var here = position.Track[position.Node];
            foreach (var node in route)
            {
                var point = position.Track[node];
                if (GeoMath.DistanceMiles(here.Latitude, here.Longitude, point.Latitude, point.Longitude) >= HeadingMiles)
                {
                    return position.Track.Bearing(node, position.Node);
                }
            }

            return null;
        }

        private static bool PassesAny(TrackNetwork track, IReadOnlyList<int> route, IReadOnlyCollection<int> beaconNodes)
        {
            if (route.Any(beaconNodes.Contains))
            {
                return true;
            }

            return beaconNodes.Any(beacon =>
            {
                var at = track[beacon];
                for (var i = 1; i < route.Count; i++)
                {
                    var (a, b) = (track[route[i - 1]], track[route[i]]);
                    var (_, meters, _) = GeoMath.ProjectOntoSegment(
                        at.Latitude, at.Longitude, a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                    if (meters < PassingBeaconMiles * GeoMath.MetersPerMile)
                    {
                        return true;
                    }
                }

                return false;
            });
        }
    }
}
