using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Web.Server.Services;

namespace Web.Server.Entities
{
    public class Beacon : EntityBase, IEquatable<Beacon?>
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int ID { get; set; }

        [Required]
        public int OwnerID { get; set; }

        public User Owner { get; set; }

        [Required]
        public string Name { get; set; }

        /// <summary>
        /// Two-letter postal abbreviation of the state the beacon is in, such as WI.
        /// </summary>
        [Required]
        [MaxLength(BeaconState.Length)]
        public string State { get; set; } = BeaconState.Default;

        public ICollection<BeaconRailroad> BeaconRailroads { get; set; } = [];

        /// <summary>
        /// The beacon railroads that take part in telemetry processing. Disabled rows are left out, so
        /// telemetry heard at this beacon is never placed on a disabled subdivision.
        /// </summary>
        [NotMapped]
        public IReadOnlyList<BeaconRailroad> EnabledBeaconRailroads => BeaconRailroads.Where(br => br.Enabled).ToList();

        /// <summary>
        /// True when the beacon has beacon railroads and an admin has disabled every one of them. Such a beacon is
        /// out of service: it is left off Server Health and its status changes are not announced.
        /// </summary>
        [NotMapped]
        public bool IsDisabled => BeaconRailroads.Count > 0 && BeaconRailroads.All(br => !br.Enabled);

        public ICollection<Telemetry> Telemetries { get; set; } = [];

        /// <summary>
        /// Number of Rugby Junction Train SDR instances that should be running on this beacon PC. Null means the count is not checked.
        /// </summary>
        public int? ExpectedTrainSdrCount { get; set; }

        /// <summary>
        /// Number of SoftEOT instances that should be running on this beacon PC. Null means the count is not checked.
        /// </summary>
        public int? ExpectedSoftEotCount { get; set; }

        /// <summary>
        /// Number of SoftDPU instances that should be running on this beacon PC. Null means the count is not checked.
        /// </summary>
        public int? ExpectedSoftDpuCount { get; set; }

        /// <summary>
        /// Web page with a read-only view of the beacon PC's desktop, such as a VDO.Ninja view link. Only Admins and the
        /// beacon's Custodians may see it. Null when the beacon has none.
        /// </summary>
        [MaxLength(BeaconRemoteViewUrl.MaxLength)]
        public string? RemoteViewUrl { get; set; }

        public override bool Equals(object? obj)
        {
            return Equals(obj as Beacon);
        }

        public bool Equals(Beacon? other)
        {
            return other is not null &&
                   CreatedAt == other.CreatedAt &&
                   LastUpdate == other.LastUpdate &&
                   ID == other.ID &&
                   OwnerID == other.OwnerID &&
                   Name == other.Name &&
                   ExpectedTrainSdrCount == other.ExpectedTrainSdrCount &&
                   ExpectedSoftEotCount == other.ExpectedSoftEotCount &&
                   ExpectedSoftDpuCount == other.ExpectedSoftDpuCount &&
                   RemoteViewUrl == other.RemoteViewUrl &&
                   EqualityComparer<User>.Default.Equals(Owner, other.Owner) &&
                   EqualityComparer<ICollection<BeaconRailroad>>.Default.Equals(BeaconRailroads, other.BeaconRailroads) &&
                   EqualityComparer<ICollection<Telemetry>>.Default.Equals(Telemetries, other.Telemetries);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(CreatedAt, LastUpdate, ID, OwnerID, Owner, Name, BeaconRailroads, Telemetries);
        }

        public static bool operator ==(Beacon? left, Beacon? right)
        {
            return EqualityComparer<Beacon>.Default.Equals(left, right);
        }

        public static bool operator !=(Beacon? left, Beacon? right)
        {
            return !(left == right);
        }
    }
}
