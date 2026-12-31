using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Web.Server.Entities
{
    /// <summary>
    /// The record of one map pin merged into another. The names are copied, so the record stays
    /// readable whatever happens to the pins, beacon or subdivision. CreatedAt is the time of the merge.
    /// </summary>
    public class MapPinMerge : EntityBase
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int ID { get; set; }

        /// <summary>One of <see cref="MapPinMergeKind"/>.</summary>
        [Required]
        [StringLength(20)]
        public string Kind { get; set; } = string.Empty;

        public int BeaconID { get; set; }

        public string BeaconName { get; set; } = string.Empty;

        public int SubdivisionID { get; set; }

        public string SubdivisionName { get; set; } = string.Empty;

        public string? Direction { get; set; }

        public int SurvivingMapPinID { get; set; }

        public int RemovedMapPinID { get; set; }

        /// <summary>The surviving pin's addresses before the merge, as JSON.</summary>
        public string SurvivingAddressesJson { get; set; } = "[]";

        /// <summary>The removed pin's addresses, as JSON.</summary>
        public string RemovedAddressesJson { get; set; } = "[]";

        /// <summary>When both pins were heard at each beacon they shared, as JSON. Empty for a single-track merge.</summary>
        public string EvidenceJson { get; set; } = "[]";
    }

    public static class MapPinMergeKind
    {
        /// <summary>Both pins were at a single-track beacon at the same time.</summary>
        public const string SingleTrack = "SingleTrack";

        /// <summary>Both pins moved between the same two beacons together.</summary>
        public const string Movement = "Movement";
    }
}
