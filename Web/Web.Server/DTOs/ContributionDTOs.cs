using Web.Server.Enums;

namespace Web.Server.DTOs
{
    /// <summary>
    /// A contribution as shown on the admin pages.
    /// </summary>
    public class ContributionDTO
    {
        public int ID { get; set; }

        /// <summary>
        /// Null when the user has been deleted.
        /// </summary>
        public int? UserID { get; set; }

        public string ContributorName { get; set; } = string.Empty;

        public ContributionKind Kind { get; set; }

        public DateTime ReceivedOn { get; set; }

        public DateTime? EndedOn { get; set; }

        public decimal? Amount { get; set; }

        public string? PaymentMethod { get; set; }

        public string? Description { get; set; }

        public int? BeaconID { get; set; }

        public string? BeaconName { get; set; }

        public ContributionExemptionReason? ExemptionReason { get; set; }

        public ContributionAccessGrant AccessGrant { get; set; }

        public DateTime? AccessUntil { get; set; }

        public string? Notes { get; set; }

        public string? RecordedByName { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime LastUpdate { get; set; }
    }

    /// <summary>
    /// The body of a create or update. <see cref="UserID"/> is used on create only; a contribution never moves to another user.
    /// Dates are calendar days; any time of day is dropped.
    /// </summary>
    public class SaveContributionDTO
    {
        public int UserID { get; set; }

        public ContributionKind Kind { get; set; }

        public DateTime ReceivedOn { get; set; }

        public DateTime? EndedOn { get; set; }

        public decimal? Amount { get; set; }

        public string? PaymentMethod { get; set; }

        public string? Description { get; set; }

        public int? BeaconID { get; set; }

        /// <summary>
        /// Required for an exemption; ignored for every other kind.
        /// </summary>
        public ContributionExemptionReason? ExemptionReason { get; set; }

        public ContributionAccessGrant AccessGrant { get; set; }

        public DateTime? AccessUntil { get; set; }

        public string? Notes { get; set; }
    }

    /// <summary>
    /// Told to a signed-in user whose access ends within <c>ContributionService.DueSoonDays</c> days, so the map can
    /// warn them before they are blocked.
    /// </summary>
    public class AccessEndingDTO
    {
        /// <summary>
        /// The last day of access, UTC midnight.
        /// </summary>
        public DateTime EndsOn { get; set; }

        /// <summary>
        /// What runs out, which says what the user should do: donate, have their age verified, or ask to renew.
        /// </summary>
        public AccessLapseReason Reason { get; set; }
    }

    /// <summary>
    /// A user's access and contribution totals, worked out from all of their contributions.
    /// </summary>
    public class ContributionSummaryDTO
    {
        public ContributionAccessStatus Status { get; set; }

        /// <summary>
        /// The last day of access for Current, DueSoon and Lapsed; null otherwise.
        /// </summary>
        public DateTime? AccessUntil { get; set; }

        /// <summary>
        /// The beacon behind Hosting or HostBeaconDisabled; null when the beacon was removed or for other statuses.
        /// </summary>
        public string? HostedBeaconName { get; set; }

        /// <summary>
        /// When hosting of <see cref="HostedBeaconName"/> started.
        /// </summary>
        public DateTime? HostingSince { get; set; }

        public int Count { get; set; }

        public decimal MoneyTotal { get; set; }

        public int HardwareCount { get; set; }

        public decimal HardwareValueTotal { get; set; }

        public int HostFinderCount { get; set; }

        public int OtherCount { get; set; }

        public int ExemptionCount { get; set; }

        /// <summary>
        /// Set when the status (NoExpiration, Current, DueSoon or Lapsed) comes from an exemption rather than from
        /// something the user gave: the reason of that exemption. Null otherwise.
        /// </summary>
        public ContributionExemptionReason? ExemptionReason { get; set; }

        public DateTime? LastReceivedOn { get; set; }
    }
}
