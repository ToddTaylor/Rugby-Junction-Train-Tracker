namespace Web.Server.DTOs
{
    public class MapPinDTO : IEquatable<MapPinDTO?>
    {
        public required int ID { get; set; }

        public required int BeaconID { get; set; }

        public string? ShareCode { get; set; }

        public required string BeaconName { get; set; }

        public required DateTime CreatedAt { get; set; }

        public required DateTime LastUpdate { get; set; }

        /// <summary>The timetable direction, N, S, E or W, shown as text. Null when it is not known.</summary>
        public string? Direction { get; set; }

        /// <summary>The compass bearing of the track, 0 to 359, for drawing the arrow. Null when <see cref="Direction"/> is.</summary>
        public int? Heading { get; set; }

        public required double Latitude { get; set; }

        public required double Longitude { get; set; }

        public required double Milepost { get; set; }

        public bool? Moving { get; set; }

        public bool IsLocal { get; set; }

        public string? Railroad { get; set; }

        public string? Subdivision { get; set; }

        public int? SubdivisionID { get; set; }

        public List<AddressDTO>? Addresses { get; set; }

            /// <summary>
            /// Indicates whether this train has at least one DPU address.
            /// Visible to all users, even when address details are hidden from Viewers.
            /// </summary>
            public bool HasDpu { get; set; }

        /// <summary>
        /// Distinct address source types (for example HOT/EOT/DPU), visible to all users.
        /// </summary>
        public List<string> AddressSourceTypes { get; set; } = [];

        /// <summary>
        /// Source type of the address heard most recently, visible to all users. The map removes some pins sooner by it.
        /// </summary>
        public string? ActiveSourceType { get; set; }

        public override bool Equals(object? obj)
        {
            return Equals(obj as MapPinDTO);
        }

        public bool Equals(MapPinDTO? other)
        {
            return other is not null &&
                   ID == other.ID &&
                   BeaconID == other.BeaconID &&
                   ShareCode == other.ShareCode &&
                   BeaconName == other.BeaconName &&
                   CreatedAt == other.CreatedAt &&
                   LastUpdate == other.LastUpdate &&
                   Direction == other.Direction &&
                   Heading == other.Heading &&
                   Latitude == other.Latitude &&
                   Longitude == other.Longitude &&
                   Milepost == other.Milepost &&
                   Moving == other.Moving &&
                   IsLocal == other.IsLocal &&
                   Railroad == other.Railroad &&
                   Subdivision == other.Subdivision &&
                   SubdivisionID == other.SubdivisionID &&
                   ((Addresses == null && other.Addresses == null) ||
                    (Addresses != null && other.Addresses != null && Addresses.SequenceEqual(other.Addresses))) && // Custom comparer that works.
                       HasDpu == other.HasDpu &&
                       ActiveSourceType == other.ActiveSourceType &&
                       AddressSourceTypes.SequenceEqual(other.AddressSourceTypes);
        }

        public override int GetHashCode()
        {
            HashCode hash = new HashCode();
            hash.Add(ID);
            hash.Add(BeaconID);
            hash.Add(ShareCode);
            hash.Add(BeaconName);
            hash.Add(CreatedAt);
            hash.Add(LastUpdate);
            hash.Add(Direction);
            hash.Add(Heading);
            hash.Add(Latitude);
            hash.Add(Longitude);
            hash.Add(Milepost);
            hash.Add(Moving);
            hash.Add(IsLocal);
            hash.Add(Railroad);
            hash.Add(Subdivision);
            hash.Add(SubdivisionID);
            hash.Add(Addresses);
            hash.Add(HasDpu);
            hash.Add(ActiveSourceType);
            hash.Add(AddressSourceTypes);
            return hash.ToHashCode();
        }

        public static bool operator ==(MapPinDTO? left, MapPinDTO? right)
        {
            return EqualityComparer<MapPinDTO>.Default.Equals(left, right);
        }

        public static bool operator !=(MapPinDTO? left, MapPinDTO? right)
        {
            return !(left == right);
        }
    }
}
