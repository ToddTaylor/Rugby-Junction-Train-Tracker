using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Web.Server.Enums;

namespace Web.Server.Entities
{
    public class Subdivision : EntityBase, IEquatable<Subdivision?>
    {
        public int? CustodianId { get; set; }

        public User? Custodian { get; set; }

        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int ID { get; set; }

        [Required]
        public int RailroadID { get; set; }

        public Railroad Railroad { get; set; }

        [Required]
        public bool DpuCapable { get; set; } = false;

        [Required]
        public string Name { get; set; }

        /// <summary>
        /// The directions trains are shown to travel in, as in the railroad's timetable.
        /// </summary>
        [Required]
        public TimetableDirection TimetableDirection { get; set; } = TimetableDirection.NorthSouth;

        /// <summary>
        /// Comma or line-separated list of Address IDs that are considered local trains in this subdivision.
        /// </summary>
        public string? LocalTrainAddressIDs { get; set; }

        [NotMapped]
        public ICollection<BeaconRailroad> BeaconRailroads { get; set; } = [];

        /// <summary>
        /// Trackage rights this subdivision grants to other subdivisions.
        /// </summary>
        public ICollection<SubdivisionTrackageRight> GrantedTrackageRights { get; set; } = [];

        /// <summary>
        /// Trackage rights this subdivision has on other subdivisions.
        /// </summary>
        public ICollection<SubdivisionTrackageRight> HasTrackageRights { get; set; } = [];

        public override bool Equals(object? obj)
        {
            return Equals(obj as Subdivision);
        }

        public bool Equals(Subdivision? other)
        {
            return other is not null &&
                   CreatedAt == other.CreatedAt &&
                   LastUpdate == other.LastUpdate &&
                   ID == other.ID &&
                   RailroadID == other.RailroadID &&
                   EqualityComparer<Railroad>.Default.Equals(Railroad, other.Railroad) &&
                   DpuCapable == other.DpuCapable &&
                   Name == other.Name &&
                   TimetableDirection == other.TimetableDirection &&
                   LocalTrainAddressIDs == other.LocalTrainAddressIDs &&
                   BeaconRailroads.SequenceEqual(other.BeaconRailroads); // Custom comparer that works.
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(CreatedAt, LastUpdate, ID, RailroadID, Railroad, DpuCapable, Name, LocalTrainAddressIDs);
        }

        public static bool operator ==(Subdivision? left, Subdivision? right)
        {
            return EqualityComparer<Subdivision>.Default.Equals(left, right);
        }

        public static bool operator !=(Subdivision? left, Subdivision? right)
        {
            return !(left == right);
        }
    }
}
