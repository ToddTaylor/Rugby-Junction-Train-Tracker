using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Web.Server.Entities
{
    /// <summary>
    /// Settings for merging map pins, in one row. With no row, the defaults here apply.
    /// </summary>
    public class MapPinMergeConfiguration : EntityBase
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int ID { get; set; }

        /// <summary>
        /// Whether a DPU pin and a HOT/EOT pin that move together are merged at multiple-track beacons.
        /// Merging at single-track beacons does not depend on it.
        /// </summary>
        public bool MovementMergeEnabled { get; set; } = true;
    }
}
