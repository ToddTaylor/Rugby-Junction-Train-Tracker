using System.Text.Json.Serialization;

namespace Web.Server.DTOs
{
    /// <summary>Why a train is shown between beacons, or still at its last one, without having been heard lately.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum TrainBetweenBeaconsStatus
    {
        /// <summary>It is somewhere on the way to one of the beacons ahead.</summary>
        BetweenBeacons,

        /// <summary>It should have reached a beacon ahead by now, so it may have stopped.</summary>
        Overdue,

        /// <summary>No beacon of its railroad is ahead.</summary>
        PastLastBeacon,

        /// <summary>It has been heard at one beacon only, so it is shown there.</summary>
        DirectionUnknown
    }

    /// <summary>
    /// A train that has not been heard for a few minutes. It carries no addresses, so every user may see it.
    /// </summary>
    public sealed record TrainBetweenBeaconsDTO
    {
        public required int MapPinID { get; init; }

        public string? ShareCode { get; init; }

        public required string Railroad { get; init; }

        /// <summary>The beacon that heard the train last.</summary>
        public required int BeaconID { get; init; }

        public required string BeaconName { get; init; }

        public required int SubdivisionID { get; init; }

        /// <summary>The timetable direction, N, S, E or W, shown as text. Null when it is not known.</summary>
        public string? Direction { get; init; }

        /// <summary>The compass bearing of the track, 0 to 359, for drawing the arrow. Null when <see cref="Direction"/> is.</summary>
        public int? Heading { get; init; }

        public bool IsLocal { get; init; }

        /// <summary>When the train was last heard (UTC).</summary>
        public required DateTime LastUpdate { get; init; }

        public required TrainBetweenBeaconsStatus Status { get; init; }

        /// <summary>
        /// Its last reading said it was not moving. It is placed like any other train: a train standing at a beacon
        /// keeps being heard, so silence means it has probably left. It may still be there.
        /// </summary>
        public bool ReportedStopped { get; init; }

        /// <summary>The beacons the train may reach next. More than one past a junction.</summary>
        public IReadOnlyList<NextBeaconDTO> NextBeacons { get; init; } = [];

        /// <summary>For PastLastBeacon, the track leading away from the beacon, as [latitude, longitude] points.</summary>
        public IReadOnlyList<double[]>? AheadPath { get; init; }
    }

    public sealed record NextBeaconDTO
    {
        public required int BeaconID { get; init; }

        public required string BeaconName { get; init; }

        /// <summary>The <see cref="BeaconSegmentDTO"/> that leads there.</summary>
        public required string SegmentID { get; init; }

        public required double Miles { get; init; }
    }

    /// <summary>The track between two neighboring beacons.</summary>
    public sealed record BeaconSegmentDTO
    {
        public required string ID { get; init; }

        /// <summary>The beacon at the start of the path.</summary>
        public required int FromBeaconID { get; init; }

        /// <summary>The beacon at the end of the path.</summary>
        public required int ToBeaconID { get; init; }

        public required double Miles { get; init; }

        /// <summary>The track as [latitude, longitude] points.</summary>
        public required IReadOnlyList<double[]> Path { get; init; }
    }

    /// <summary>The trains between beacons, as pushed to open maps.</summary>
    public record TrainsBetweenBeaconsDTO
    {
        /// <summary>Changes when the segments do. A map that holds another version fetches them again.</summary>
        public required string SegmentsVersion { get; init; }

        public required IReadOnlyList<TrainBetweenBeaconsDTO> Trains { get; init; }
    }

    /// <summary>The trains between beacons with the track to draw them on, as fetched by a map when it opens.</summary>
    public sealed record TrainsBetweenBeaconsSnapshotDTO : TrainsBetweenBeaconsDTO
    {
        public required IReadOnlyList<BeaconSegmentDTO> Segments { get; init; }
    }
}
