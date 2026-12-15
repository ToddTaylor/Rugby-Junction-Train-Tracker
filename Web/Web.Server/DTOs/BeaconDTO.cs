

namespace Web.Server.DTOs
{
    public class BeaconDTO : IEquatable<BeaconDTO?>
    {
        public int ID { get; set; }

        public int OwnerID { get; set; }

        public string Name { get; set; }

        /// <summary>
        /// Two-letter postal abbreviation of the state the beacon is in, such as WI.
        /// </summary>
        public string State { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }

        public DateTime LastUpdate { get; set; }

        /// <summary>
        /// Web page with a read-only view of the beacon PC's desktop. Null when the beacon has none or the caller
        /// may not see it: only Admins and the beacon's Custodians get it.
        /// </summary>
        public string? RemoteViewUrl { get; set; }

        public required ICollection<BeaconRailroadDTO> BeaconRailroads { get; set; }

        public override bool Equals(object? obj)
        {
            return Equals(obj as BeaconDTO);
        }

        public bool Equals(BeaconDTO? other)
        {
            return other is not null &&
                   ID == other.ID &&
                   OwnerID == other.OwnerID &&
                   Name == other.Name &&
                   CreatedAt == other.CreatedAt &&
                   LastUpdate == other.LastUpdate &&
                   RemoteViewUrl == other.RemoteViewUrl &&
                   EqualityComparer<ICollection<BeaconRailroadDTO>>.Default.Equals(BeaconRailroads, other.BeaconRailroads);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(ID, OwnerID, Name, CreatedAt, LastUpdate, BeaconRailroads);
        }

        public static bool operator ==(BeaconDTO? left, BeaconDTO? right)
        {
            return EqualityComparer<BeaconDTO>.Default.Equals(left, right);
        }

        public static bool operator !=(BeaconDTO? left, BeaconDTO? right)
        {
            return !(left == right);
        }
    }
}
