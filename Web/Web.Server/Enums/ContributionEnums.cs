using System.Text.Json.Serialization;

namespace Web.Server.Enums
{
    /// <summary>
    /// How a user supported the train tracker.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ContributionKind
    {
        /// <summary>
        /// A donation in dollars.
        /// </summary>
        Money,

        /// <summary>
        /// A donated computer, SDR, antenna or other equipment.
        /// </summary>
        Hardware,

        /// <summary>
        /// Found a home or business willing to host a beacon PC.
        /// </summary>
        HostFinder,

        /// <summary>
        /// Hosts a beacon PC at their own home or business. Not a donation, but it earns access while they host.
        /// </summary>
        BeaconHost,

        /// <summary>
        /// Any other kind of help.
        /// </summary>
        Other
    }

    /// <summary>
    /// What a contribution does to the contributor's access.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ContributionAccessGrant
    {
        /// <summary>
        /// The contribution is recorded without changing access.
        /// </summary>
        None,

        /// <summary>
        /// Access lasts until <c>Contribution.AccessUntil</c>.
        /// </summary>
        UntilDate,

        /// <summary>
        /// Lifetime access: it never lapses, and the user never needs to give again.
        /// </summary>
        NoExpiration,

        /// <summary>
        /// Beacon hosts only: access lasts while the beacon is in service and hosting has not ended.
        /// </summary>
        WhileHosting
    }

    /// <summary>
    /// A user's access, worked out from all of their contributions.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ContributionAccessStatus
    {
        /// <summary>
        /// No contribution sets access.
        /// </summary>
        None,

        /// <summary>
        /// Access ends on a date more than <c>ContributionService.DueSoonDays</c> days away.
        /// </summary>
        Current,

        /// <summary>
        /// Access ends within <c>ContributionService.DueSoonDays</c> days.
        /// </summary>
        DueSoon,

        /// <summary>
        /// The last access date has passed.
        /// </summary>
        Lapsed,

        /// <summary>
        /// A contribution grants access with no end.
        /// </summary>
        NoExpiration,

        /// <summary>
        /// The user hosts a beacon that is in service.
        /// </summary>
        Hosting,

        /// <summary>
        /// The user hosts a beacon, but every railroad of that beacon is disabled or the beacon was removed.
        /// </summary>
        HostBeaconDisabled,

        /// <summary>
        /// Admins and Custodians run the tracker and need no contribution for access.
        /// </summary>
        Exempt
    }
}
