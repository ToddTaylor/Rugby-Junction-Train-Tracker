using System.Security.Cryptography;
using System.Text;
using Web.Server.DTOs;
using Web.Server.Entities;

namespace Web.Server.Services
{
    public interface ITrainsBetweenBeaconsStore
    {
        /// <summary>The latest trains and segments. Empty until the first refresh after startup.</summary>
        TrainsBetweenBeaconsSnapshotDTO Current { get; }

        /// <summary>The latest neighbor map. Empty until the first refresh after startup.</summary>
        BeaconNeighborMap NeighborMap { get; }

        /// <summary>The neighbor map for these beacon railroads. Rebuilt only when a beacon was added, moved or removed.</summary>
        BeaconNeighborMap GetNeighborMap(IReadOnlyCollection<BeaconRailroad> beaconRailroads);

        /// <summary>Keeps the trains as the latest. Returns the message for open maps, or null when nothing changed.</summary>
        TrainsBetweenBeaconsDTO? Replace(IReadOnlyList<TrainBetweenBeaconsDTO> trains);
    }

    /// <summary>
    /// Holds the neighbor map and the trains between beacons in memory. Registered as a singleton; only
    /// <c>TrainsBetweenBeaconsMonitorService</c> changes it.
    /// </summary>
    public class TrainsBetweenBeaconsStore : ITrainsBetweenBeaconsStore
    {
        private readonly ILogger<TrainsBetweenBeaconsStore> _logger;
        private readonly Lazy<IReadOnlyDictionary<string, TrackNetwork>> _track = new(TrackNetwork.LoadAll);

        private BeaconNeighborMap _map = BeaconNeighborMap.Empty;
        private IReadOnlyList<BeaconSegmentDTO> _segments = [];
        private string _version = string.Empty;
        private TrainsBetweenBeaconsSnapshotDTO _current = new() { SegmentsVersion = string.Empty, Segments = [], Trains = [] };

        public TrainsBetweenBeaconsStore(ILogger<TrainsBetweenBeaconsStore> logger)
        {
            _logger = logger;
        }

        public TrainsBetweenBeaconsSnapshotDTO Current => Volatile.Read(ref _current);

        public BeaconNeighborMap NeighborMap => Volatile.Read(ref _map);

        public BeaconNeighborMap GetNeighborMap(IReadOnlyCollection<BeaconRailroad> beaconRailroads)
        {
            var version = GetVersion(beaconRailroads);
            if (version == _version)
            {
                return _map;
            }

            Volatile.Write(ref _map, BeaconNeighborMap.Build(beaconRailroads, _track.Value));
            _segments = _map.Segments.Select(segment => new BeaconSegmentDTO
            {
                ID = segment.ID,
                FromBeaconID = segment.First.BeaconID,
                ToBeaconID = segment.Second.BeaconID,
                Miles = Math.Round(segment.Path.Miles, 1),
                Path = TrainsBetweenBeaconsCalculator.ToPoints(segment.Path)
            }).ToList();
            _version = version;
            _logger.LogInformation("Found {SegmentCount} pairs of neighboring beacons.", _segments.Count);
            return _map;
        }

        public TrainsBetweenBeaconsDTO? Replace(IReadOnlyList<TrainBetweenBeaconsDTO> trains)
        {
            var previous = Current;
            if (previous.SegmentsVersion == _version && previous.Trains.Select(ToKey).SequenceEqual(trains.Select(ToKey)))
            {
                return null;
            }

            Volatile.Write(ref _current, new TrainsBetweenBeaconsSnapshotDTO { SegmentsVersion = _version, Segments = _segments, Trains = trains });
            return new TrainsBetweenBeaconsDTO { SegmentsVersion = _version, Trains = trains };
        }

        /// <summary>Everything about a train that can change while the segments stay the same.</summary>
        private static object ToKey(TrainBetweenBeaconsDTO train) =>
            (train.MapPinID, train.ShareCode, train.BeaconID, train.BeaconName, train.SubdivisionID, (train.Direction, train.Heading, train.IsLocal,
                train.LastUpdate, train.Status, string.Join('|', train.NextBeacons.Select(next => $"{next.SegmentID}:{next.BeaconName}"))));

        private static string GetVersion(IEnumerable<BeaconRailroad> beaconRailroads)
        {
            var text = string.Join(';', beaconRailroads
                .OrderBy(br => br.BeaconID).ThenBy(br => br.SubdivisionID)
                .Select(br => FormattableString.Invariant(
                    $"{br.BeaconID},{br.SubdivisionID},{br.Latitude},{br.Longitude},{br.Subdivision.RailroadID},{br.Subdivision.Railroad.Name}")));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
        }
    }
}
