using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Web.Server.Enums;

namespace Web.Server.Entities
{
    /// <summary>
    /// Something a user gave to keep the train tracker running: money, hardware, a beacon host they found, or
    /// hosting a beacon PC themselves. An exemption, which excuses a user from contributing, is kept here too.
    /// A contribution may set how long the user's access lasts.
    /// </summary>
    public class Contribution : EntityBase
    {
        public const int MaxContributorNameLength = 51;
        public const int MaxPaymentMethodLength = 50;
        public const int MaxDescriptionLength = 500;
        public const int MaxNotesLength = 1000;

        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int ID { get; set; }

        /// <summary>
        /// The contributor. Null once the user is deleted; the contribution is kept under <see cref="ContributorName"/>.
        /// </summary>
        public int? UserID { get; set; }

        public User? User { get; set; }

        /// <summary>
        /// The contributor's name, copied from the user on every save so it survives the user being deleted.
        /// </summary>
        [Required]
        [MaxLength(MaxContributorNameLength)]
        public string ContributorName { get; set; } = string.Empty;

        public ContributionKind Kind { get; set; }

        /// <summary>
        /// UTC midnight of the day it was received. For a beacon host, the day hosting started.
        /// </summary>
        public DateTime ReceivedOn { get; set; }

        /// <summary>
        /// Beacon hosts only: UTC midnight of the day they stopped hosting.
        /// </summary>
        public DateTime? EndedOn { get; set; }

        /// <summary>
        /// Dollars for money; the estimated value for hardware and other contributions. Null for host finders, beacon
        /// hosts and exemptions.
        /// </summary>
        public decimal? Amount { get; set; }

        /// <summary>
        /// Money only: how it was paid, such as PayPal or Check.
        /// </summary>
        [MaxLength(MaxPaymentMethodLength)]
        public string? PaymentMethod { get; set; }

        /// <summary>
        /// What was donated, a money reference, or a description of another contribution. Null for host finders and
        /// beacon hosts, whose beacon says where the host is, and for exemptions, whose reason says why.
        /// </summary>
        [MaxLength(MaxDescriptionLength)]
        public string? Description { get; set; }

        /// <summary>
        /// Beacon hosts: the beacon they host. Host finders: the beacon at the host they found. Null for other kinds
        /// and when the beacon is deleted.
        /// </summary>
        public int? BeaconID { get; set; }

        public Beacon? Beacon { get; set; }

        /// <summary>
        /// Exemptions only: why the user is excused from contributing. Null for every other kind.
        /// </summary>
        public ContributionExemptionReason? ExemptionReason { get; set; }

        public ContributionAccessGrant AccessGrant { get; set; }

        /// <summary>
        /// UTC midnight of the last day of access, when <see cref="AccessGrant"/> is UntilDate.
        /// </summary>
        public DateTime? AccessUntil { get; set; }

        [MaxLength(MaxNotesLength)]
        public string? Notes { get; set; }

        /// <summary>
        /// The Admin or Custodian who last saved it. Null once that user is deleted.
        /// </summary>
        public int? RecordedByUserID { get; set; }

        public User? RecordedBy { get; set; }
    }
}
