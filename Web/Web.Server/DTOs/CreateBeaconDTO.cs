


namespace Web.Server.DTOs
{
    public class CreateBeaconDTO : IEquatable<CreateBeaconDTO?>
    {
        public required int OwnerID { get; set; }

        public string? Name { get; set; }

        /// <summary>
        /// Two-letter postal abbreviation of the state the beacon is in, such as WI.
        /// </summary>
        public string? State { get; set; }

        /// <summary>
        /// Web page with a read-only view of the beacon PC's desktop. Empty or null removes it.
        /// </summary>
        public string? RemoteViewUrl { get; set; }

        public override bool Equals(object? obj)
        {
            return Equals(obj as CreateBeaconDTO);
        }

        public bool Equals(CreateBeaconDTO? other)
        {
            return other is not null &&
                   OwnerID == other.OwnerID &&
                   Name == other.Name &&
                   RemoteViewUrl == other.RemoteViewUrl;
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(OwnerID, Name, RemoteViewUrl);
        }

        public static bool operator ==(CreateBeaconDTO? left, CreateBeaconDTO? right)
        {
            return EqualityComparer<CreateBeaconDTO>.Default.Equals(left, right);
        }

        public static bool operator !=(CreateBeaconDTO? left, CreateBeaconDTO? right)
        {
            return !(left == right);
        }
    }
}
