
namespace Web.Server.DTOs
{
    public class MapPinLatestDTO : IEquatable<MapPinLatestDTO?>
    {
        public required int BeaconID { get; set; }

        public required int SubdivisionID { get; set; }

        public string? Railroad { get; set; }

        public string? Subdivision { get; set; }

        public required DateTime LastUpdate { get; set; }

        /// <summary>The timetable direction, N, S, E or W, shown as text. Null when it is not known.</summary>
        public string? Direction { get; set; }

        /// <summary>The compass bearing of the track, 0 to 359, for drawing the arrow. Null when <see cref="Direction"/> is.</summary>
        public int? Heading { get; set; }

        public override bool Equals(object? obj)
        {
            return Equals(obj as MapPinLatestDTO);
        }

        public bool Equals(MapPinLatestDTO? other)
        {
            return other is not null &&
                   BeaconID == other.BeaconID &&
                   SubdivisionID == other.SubdivisionID &&
                   Railroad == other.Railroad &&
                   Subdivision == other.Subdivision &&
                   LastUpdate == other.LastUpdate &&
                   Direction == other.Direction &&
                   Heading == other.Heading;
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(BeaconID, SubdivisionID, Railroad, Subdivision, LastUpdate, Direction, Heading);
        }

        public static bool operator ==(MapPinLatestDTO? left, MapPinLatestDTO? right)
        {
            return EqualityComparer<MapPinLatestDTO>.Default.Equals(left, right);
        }

        public static bool operator !=(MapPinLatestDTO? left, MapPinLatestDTO? right)
        {
            return !(left == right);
        }
    }
}
