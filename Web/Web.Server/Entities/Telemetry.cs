using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Web.Server.Entities
{
    public class Telemetry : EntityBase, IEquatable<Telemetry?>
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int ID { get; set; }

        public int BeaconID { get; set; }

        public Beacon Beacon { get; set; }

        [Required]
        public int AddressID { get; set; }

        public int? TrainID { get; set; }

        public decimal? BrakePipePressure { get; set; }

        public bool? Moving { get; set; }

        /// <summary>
        /// The source of the alert.
        /// HOT, EOT, DPU, HBD
        /// </summary>
        [Required]
        public string Source { get; set; }

        /// <summary>
        /// Indicates whether this telemetry record has been discarded and not to be used in processing.
        /// </summary>
        public bool Discarded { get; set; }

        /// <summary>
        /// Reason why this telemetry record was discarded (if applicable).
        /// </summary>
        public string? DiscardReason { get; set; }

        /// <summary>
        /// A message about telemetry that was NOT discarded, such as a map pin merge it caused.
        /// </summary>
        public string? Note { get; set; }

        /// <summary>
        /// The map pin this telemetry was applied to, or null if it was discarded or predates
        /// per-pin tracking. Two trains can share an address ID, so rules that compare a train's
        /// recent readings group them by map pin rather than by address.
        /// </summary>
        public int? MapPinID { get; set; }

        public override bool Equals(object? obj)
        {
            return Equals(obj as Telemetry);
        }

        public bool Equals(Telemetry? other)
        {
            return other is not null &&
                CreatedAt == other.CreatedAt &&
                LastUpdate == other.LastUpdate &&
                ID == other.ID &&
                BeaconID == other.BeaconID &&
                EqualityComparer<Beacon>.Default.Equals(Beacon, other.Beacon) &&
                AddressID == other.AddressID &&
                TrainID == other.TrainID &&
                BrakePipePressure == other.BrakePipePressure &&
                Moving == other.Moving &&
                Source == other.Source &&
                Discarded == other.Discarded &&
                DiscardReason == other.DiscardReason &&
                Note == other.Note &&
                MapPinID == other.MapPinID;
        }

        public override int GetHashCode()
        {
            HashCode hash = new HashCode();
            hash.Add(CreatedAt);
            hash.Add(LastUpdate);
            hash.Add(ID);
            hash.Add(BeaconID);
            hash.Add(Beacon);
            hash.Add(AddressID);
            hash.Add(TrainID);
            hash.Add(BrakePipePressure);
            hash.Add(Moving);
            hash.Add(Source);
            hash.Add(Discarded);
            hash.Add(DiscardReason);
            hash.Add(Note);
            hash.Add(MapPinID);
            return hash.ToHashCode();
        }

        public static bool operator ==(Telemetry? left, Telemetry? right)
        {
            return EqualityComparer<Telemetry>.Default.Equals(left, right);
        }

        public static bool operator !=(Telemetry? left, Telemetry? right)
        {
            return !(left == right);
        }
    }
}