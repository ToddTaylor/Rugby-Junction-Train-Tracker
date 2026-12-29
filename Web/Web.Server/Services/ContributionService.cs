using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.Server.Services
{
    /// <summary>
    /// Records what users give to keep the train tracker running and works out how long their access lasts.
    /// A user whose access has Lapsed is refused sign-in (AuthService, AuthTokenMiddleware) until a new contribution
    /// is recorded; IsActive is not changed. Admins and Custodians are exempt. Admins and Custodians may record,
    /// change and delete contributions, except that a Custodian may not touch those of a user an Admin has locked
    /// (User.ContributionsLocked) or of a deleted user. Other users can be given an exemption,
    /// which is recorded and gives access like a contribution.
    /// </summary>
    public class ContributionService : IContributionService
    {
        /// <summary>
        /// Access that ends within this many days is reported as DueSoon.
        /// </summary>
        public const int DueSoonDays = 30;

        public const decimal MaxAmount = 1_000_000m;

        private readonly IContributionRepository _repository;
        private readonly IUserRepository _userRepository;
        private readonly IBeaconRepository _beaconRepository;
        private readonly ITimeProvider _timeProvider;

        public ContributionService(
            IContributionRepository repository,
            IUserRepository userRepository,
            IBeaconRepository beaconRepository,
            ITimeProvider timeProvider)
        {
            _repository = repository;
            _userRepository = userRepository;
            _beaconRepository = beaconRepository;
            _timeProvider = timeProvider;
        }

        public Task<List<Contribution>> GetAllAsync() => _repository.GetAllAsync();

        public Task<List<Contribution>> GetByUserIdAsync(int userId) => _repository.GetByUserIdAsync(userId);

        public Task<Contribution?> GetByIdAsync(int id) => _repository.GetByIdAsync(id);

        public async Task<ContributionSaveResult> CreateAsync(SaveContributionDTO input, User recordedBy)
        {
            var user = await _userRepository.GetByIdAsync(input.UserID);
            if (user == null)
            {
                return ContributionSaveResult.Invalid(["User not found."]);
            }

            var refusal = ChangeRefusal(recordedBy, user);
            if (refusal != null)
            {
                return ContributionSaveResult.Refused(refusal);
            }

            var contribution = new Contribution { UserID = user.ID };
            var errors = await ApplyAsync(contribution, input, user, recordedBy);
            if (errors.Count > 0)
            {
                return ContributionSaveResult.Invalid(errors);
            }

            return ContributionSaveResult.Saved(await _repository.AddAsync(contribution));
        }

        public async Task<ContributionSaveResult> UpdateAsync(int id, SaveContributionDTO input, User recordedBy)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null)
            {
                return ContributionSaveResult.Missing("Contribution not found.");
            }

            var refusal = ChangeRefusal(recordedBy, existing.User);
            if (refusal != null)
            {
                return ContributionSaveResult.Refused(refusal);
            }

            var errors = await ApplyAsync(existing, input, existing.User, recordedBy);
            if (errors.Count > 0)
            {
                return ContributionSaveResult.Invalid(errors);
            }

            var saved = await _repository.UpdateAsync(existing);
            return saved == null
                ? ContributionSaveResult.Missing("Contribution not found.")
                : ContributionSaveResult.Saved(saved);
        }

        public async Task<ContributionSaveResult> DeleteAsync(int id, User actor)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null)
            {
                return ContributionSaveResult.Missing("Contribution not found.");
            }

            var refusal = ChangeRefusal(actor, existing.User);
            if (refusal != null)
            {
                return ContributionSaveResult.Refused(refusal);
            }

            return await _repository.DeleteAsync(id)
                ? ContributionSaveResult.Saved(existing)
                : ContributionSaveResult.Missing("Contribution not found.");
        }

        public const string LockedRefusal = "An Admin has locked this user's contributions. Ask an Admin to change them.";
        public const string DeletedUserRefusal = "Only an Admin can change the contributions of a deleted user.";
        public const string NoPermissionRefusal = "You do not have permission to do this.";

        /// <summary>
        /// Why <paramref name="actor"/> may not add, change or delete the contributions of <paramref name="contributor"/>
        /// (null once that user is deleted), or null when they may. Admins always may. Custodians may, unless an Admin
        /// locked that user's contributions or the user was deleted.
        /// </summary>
        public static string? ChangeRefusal(User actor, User? contributor)
        {
            if (ServerSupportUsers.HasRole(actor, RoleNames.Admin))
            {
                return null;
            }

            if (!ServerSupportUsers.HasRole(actor, RoleNames.Custodian))
            {
                return NoPermissionRefusal;
            }

            if (contributor == null)
            {
                return DeletedUserRefusal;
            }

            return contributor.ContributionsLocked ? LockedRefusal : null;
        }

        public async Task<Dictionary<int, ContributionSummaryDTO>> GetSummariesAsync(IEnumerable<User> users)
        {
            var today = Today();
            var byUser = (await _repository.GetAllAsync())
                .Where(c => c.UserID.HasValue)
                .ToLookup(c => c.UserID!.Value);

            return users
                .DistinctBy(u => u.ID)
                .ToDictionary(u => u.ID, u => SummarizeForUser(u, byUser[u.ID], today));
        }

        public async Task<ContributionSummaryDTO> GetSummaryAsync(User user)
        {
            return SummarizeForUser(user, await _repository.GetByUserIdAsync(user.ID), Today());
        }

        public async Task<AccessLapseReason?> GetAccessLapseAsync(User user)
        {
            if (IsExempt(user))
            {
                return null;
            }

            return LapseReason(await GetSummaryAsync(user));
        }

        public async Task<AccessEndingDTO?> GetAccessEndingAsync(User user)
        {
            if (IsExempt(user))
            {
                return null;
            }

            return AccessEnding(await GetSummaryAsync(user));
        }

        /// <summary>
        /// Why a summary is Lapsed, from what gave the access that ran out; null when it is not Lapsed.
        /// </summary>
        public static AccessLapseReason? LapseReason(ContributionSummaryDTO summary) =>
            summary.Status == ContributionAccessStatus.Lapsed ? ReasonFor(summary) : null;

        /// <summary>
        /// When and why a DueSoon summary's access ends; null for any other status.
        /// </summary>
        public static AccessEndingDTO? AccessEnding(ContributionSummaryDTO summary) =>
            summary.Status == ContributionAccessStatus.DueSoon && summary.AccessUntil.HasValue
                ? new AccessEndingDTO { EndsOn = summary.AccessUntil.Value, Reason = ReasonFor(summary) }
                : null;

        /// <summary>
        /// What the access in a summary depends on: an under-18 exemption's review, another exemption, or a donation.
        /// </summary>
        private static AccessLapseReason ReasonFor(ContributionSummaryDTO summary) => summary.ExemptionReason switch
        {
            ContributionExemptionReason.Minor => AccessLapseReason.MinorReviewDue,
            null => AccessLapseReason.DonationExpired,
            _ => AccessLapseReason.ExemptionEnded,
        };

        /// <summary>
        /// Admins and Custodians run the tracker, so they need no contribution for access.
        /// </summary>
        public static bool IsExempt(User user) =>
            ServerSupportUsers.HasRole(user, RoleNames.Admin) || ServerSupportUsers.HasRole(user, RoleNames.Custodian);

        /// <summary>
        /// <see cref="Summarize"/>, except that an exempt user's status is Exempt with no end date.
        /// </summary>
        public static ContributionSummaryDTO SummarizeForUser(User user, IEnumerable<Contribution> contributions, DateTime currentDay)
        {
            var summary = Summarize(contributions, currentDay);
            if (IsExempt(user))
            {
                summary.Status = ContributionAccessStatus.Exempt;
                summary.AccessUntil = null;
                summary.HostedBeaconName = null;
                summary.HostingSince = null;
                summary.ExemptionReason = null;
            }

            return summary;
        }

        /// <summary>
        /// Works out a user's access from their contributions. The best grant wins, in this order: hosting a beacon
        /// in service, no expiration, an end date still to come (Current, then DueSoon), hosting a beacon that is
        /// disabled or removed, an end date that has passed (Lapsed), and finally None. A beacon host whose hosting
        /// has ended counts as access until the day it ended. An exemption counts like any other grant; when the status
        /// comes from one, <c>ExemptionReason</c> says why the user is exempt.
        /// </summary>
        public static ContributionSummaryDTO Summarize(IEnumerable<Contribution> contributions, DateTime currentDay)
        {
            var list = contributions.ToList();
            var today = currentDay.Date;

            var summary = new ContributionSummaryDTO
            {
                Count = list.Count,
                MoneyTotal = list.Where(c => c.Kind == ContributionKind.Money).Sum(c => c.Amount ?? 0),
                HardwareCount = list.Count(c => c.Kind == ContributionKind.Hardware),
                HardwareValueTotal = list.Where(c => c.Kind == ContributionKind.Hardware).Sum(c => c.Amount ?? 0),
                HostFinderCount = list.Count(c => c.Kind == ContributionKind.HostFinder),
                OtherCount = list.Count(c => c.Kind == ContributionKind.Other),
                ExemptionCount = list.Count(c => c.Kind == ContributionKind.Exemption),
                LastReceivedOn = list.Count > 0 ? list.Max(c => c.ReceivedOn) : null,
                Status = ContributionAccessStatus.None,
            };

            var hosting = list
                .Where(c => c.Kind == ContributionKind.BeaconHost
                    && c.AccessGrant == ContributionAccessGrant.WhileHosting
                    && c.EndedOn == null)
                .OrderByDescending(c => c.ReceivedOn)
                .ToList();

            var hostingInService = hosting.FirstOrDefault(c => c.Beacon != null && !c.Beacon.IsDisabled);
            if (hostingInService != null)
            {
                summary.Status = ContributionAccessStatus.Hosting;
                summary.HostedBeaconName = BeaconState.Label(hostingInService.Beacon!);
                summary.HostingSince = hostingInService.ReceivedOn;
                return summary;
            }

            var lifetime = list.Where(c => c.AccessGrant == ContributionAccessGrant.NoExpiration).ToList();
            if (lifetime.Count > 0)
            {
                summary.Status = ContributionAccessStatus.NoExpiration;
                summary.ExemptionReason = ExemptionBehind(lifetime);
                return summary;
            }

            var withEndDates = list
                .Select(c => (Contribution: c, Until: EffectiveAccessUntil(c)?.Date))
                .Where(x => x.Until.HasValue)
                .ToList();
            DateTime? lastDay = withEndDates.Count > 0 ? withEndDates.Max(x => x.Until!.Value) : null;
            var exemptionBehindLastDay = lastDay.HasValue
                ? ExemptionBehind(withEndDates.Where(x => x.Until == lastDay).Select(x => x.Contribution))
                : null;

            if (lastDay.HasValue && lastDay.Value >= today)
            {
                summary.AccessUntil = lastDay;
                summary.ExemptionReason = exemptionBehindLastDay;
                summary.Status = (lastDay.Value - today).TotalDays <= DueSoonDays
                    ? ContributionAccessStatus.DueSoon
                    : ContributionAccessStatus.Current;
                return summary;
            }

            var hostingDisabled = hosting.FirstOrDefault();
            if (hostingDisabled != null)
            {
                summary.Status = ContributionAccessStatus.HostBeaconDisabled;
                summary.HostedBeaconName = hostingDisabled.Beacon == null ? null : BeaconState.Label(hostingDisabled.Beacon);
                summary.HostingSince = hostingDisabled.ReceivedOn;
                return summary;
            }

            if (lastDay.HasValue)
            {
                summary.AccessUntil = lastDay;
                summary.Status = ContributionAccessStatus.Lapsed;
                summary.ExemptionReason = exemptionBehindLastDay;
            }

            return summary;
        }

        /// <summary>
        /// The reason of the exemption behind a status, when only exemptions give it: something the user gave wins,
        /// so a user with a lifetime host finder and an exemption is shown as Lifetime, not Exempt. The latest
        /// exemption wins among exemptions.
        /// </summary>
        private static ContributionExemptionReason? ExemptionBehind(IEnumerable<Contribution> granting)
        {
            var list = granting.ToList();
            if (list.Any(c => c.Kind != ContributionKind.Exemption))
            {
                return null;
            }

            return list.OrderByDescending(c => c.ReceivedOn).FirstOrDefault()?.ExemptionReason;
        }

        /// <summary>
        /// The last day of access one contribution gives, when it gives a fixed one.
        /// </summary>
        private static DateTime? EffectiveAccessUntil(Contribution c) => c.AccessGrant switch
        {
            ContributionAccessGrant.UntilDate => c.AccessUntil,
            ContributionAccessGrant.WhileHosting => c.EndedOn,
            _ => null,
        };

        /// <summary>
        /// Checks <paramref name="input"/> and, when it is valid, copies it onto <paramref name="target"/>. Fields
        /// that do not apply to the kind are cleared, so a contribution changed from Money to Hardware keeps no
        /// payment method. Returns the problems found, or none.
        /// </summary>
        private async Task<List<string>> ApplyAsync(Contribution target, SaveContributionDTO input, User? contributor, User recordedBy)
        {
            var errors = new List<string>();
            var kind = input.Kind;

            if (!Enum.IsDefined(kind))
            {
                errors.Add("Choose a type of contribution.");
                return errors;
            }

            if (!Enum.IsDefined(input.AccessGrant))
            {
                errors.Add("Choose what the contribution does to access.");
                return errors;
            }

            if (input.ReceivedOn == default)
            {
                errors.Add(kind == ContributionKind.BeaconHost ? "Enter the date hosting started." : "Enter the date received.");
            }

            var receivedOn = ToUtcDate(input.ReceivedOn);
            var endedOn = kind == ContributionKind.BeaconHost && input.EndedOn.HasValue ? ToUtcDate(input.EndedOn.Value) : (DateTime?)null;
            var accessUntil = input.AccessGrant == ContributionAccessGrant.UntilDate && input.AccessUntil.HasValue
                ? ToUtcDate(input.AccessUntil.Value)
                : (DateTime?)null;

            var amount = kind is ContributionKind.HostFinder or ContributionKind.BeaconHost or ContributionKind.Exemption ? null : input.Amount;
            var paymentMethod = kind == ContributionKind.Money ? Clean(input.PaymentMethod) : null;
            var beaconId = kind is ContributionKind.HostFinder or ContributionKind.BeaconHost ? input.BeaconID : null;
            // For host finders and beacon hosts the beacon says where the host is, and an exemption's reason says why
            // it was given, so they have no description.
            var description = kind is ContributionKind.HostFinder or ContributionKind.BeaconHost or ContributionKind.Exemption
                ? null
                : Clean(input.Description);
            var exemptionReason = kind == ContributionKind.Exemption ? input.ExemptionReason : null;
            var notes = Clean(input.Notes);

            switch (kind)
            {
                case ContributionKind.Money:
                    if (amount is null or <= 0)
                    {
                        errors.Add("Enter an amount greater than zero.");
                    }
                    break;
                case ContributionKind.Hardware:
                    if (description == null)
                    {
                        errors.Add("Describe the hardware donated.");
                    }
                    break;
                case ContributionKind.HostFinder:
                    if (beaconId == null)
                    {
                        errors.Add("Choose the beacon at the host they found.");
                    }
                    break;
                case ContributionKind.BeaconHost:
                    if (beaconId == null)
                    {
                        errors.Add("Choose the beacon they host.");
                    }
                    if (endedOn.HasValue && input.ReceivedOn != default && endedOn.Value < receivedOn)
                    {
                        errors.Add("Hosting cannot stop before it started.");
                    }
                    break;
                case ContributionKind.Other:
                    if (description == null)
                    {
                        errors.Add("Describe the contribution.");
                    }
                    break;
                case ContributionKind.Exemption:
                    if (exemptionReason == null || !Enum.IsDefined(exemptionReason.Value))
                    {
                        errors.Add("Choose why the user is exempt.");
                    }
                    if (input.AccessGrant is not (ContributionAccessGrant.UntilDate or ContributionAccessGrant.NoExpiration))
                    {
                        errors.Add("An exemption must give access: choose Until or Lifetime.");
                    }
                    else if (exemptionReason == ContributionExemptionReason.Minor)
                    {
                        // No birth date is kept, so an Admin must ask again at least once a year.
                        if (input.AccessGrant != ContributionAccessGrant.UntilDate)
                        {
                            errors.Add("An under-18 exemption must be reviewed: choose an Until date.");
                        }
                        else if (accessUntil.HasValue && input.ReceivedOn != default && accessUntil.Value > MinorReviewDue(receivedOn))
                        {
                            errors.Add("An under-18 exemption must be reviewed within a year of the date granted.");
                        }
                    }
                    break;
            }

            if (amount is < 0)
            {
                errors.Add("The amount cannot be negative.");
            }
            else if (amount > MaxAmount)
            {
                errors.Add($"The amount cannot be more than {MaxAmount:N0}.");
            }

            if (input.AccessGrant == ContributionAccessGrant.WhileHosting && kind != ContributionKind.BeaconHost)
            {
                errors.Add("Only a beacon host can have access while hosting.");
            }

            if (input.AccessGrant == ContributionAccessGrant.UntilDate)
            {
                if (accessUntil == null)
                {
                    errors.Add("Enter the date access lasts until.");
                }
                else if (input.ReceivedOn != default && accessUntil.Value < receivedOn)
                {
                    errors.Add("Access cannot end before the contribution was received.");
                }
            }

            AddIfTooLong(errors, paymentMethod, Contribution.MaxPaymentMethodLength, "Payment method");
            AddIfTooLong(errors, description, Contribution.MaxDescriptionLength, "Details");
            AddIfTooLong(errors, notes, Contribution.MaxNotesLength, "Notes");

            if (beaconId.HasValue && await _beaconRepository.GetByIdAsync(beaconId.Value) == null)
            {
                errors.Add("Beacon not found.");
            }

            if (errors.Count > 0)
            {
                return errors;
            }

            if (contributor != null)
            {
                var name = $"{contributor.FirstName} {contributor.LastName}".Trim();
                target.ContributorName = name.Length > Contribution.MaxContributorNameLength
                    ? name[..Contribution.MaxContributorNameLength]
                    : name;
            }

            target.Kind = kind;
            target.ReceivedOn = receivedOn;
            target.EndedOn = endedOn;
            target.Amount = amount;
            target.PaymentMethod = paymentMethod;
            target.Description = description;
            target.BeaconID = beaconId;
            target.ExemptionReason = exemptionReason;
            target.AccessGrant = input.AccessGrant;
            target.AccessUntil = accessUntil;
            target.Notes = notes;
            target.RecordedByUserID = recordedBy.ID;

            // The repository saves by ID; loaded navigations would be stale after the change.
            target.User = null;
            target.Beacon = null;
            target.RecordedBy = null;

            return errors;
        }

        /// <summary>
        /// The latest day an under-18 exemption granted on <paramref name="grantedOn"/> may last: one year later,
        /// Feb 29 becoming Feb 28, as the form's default does.
        /// </summary>
        public static DateTime MinorReviewDue(DateTime grantedOn) => grantedOn.Date.AddYears(1);

        /// <summary>
        /// The current calendar day in Central time, where the tracker and its users are. Access lasts through the
        /// end of its last day there; by the UTC day it would end at 6 or 7 PM.
        /// </summary>
        private DateTime Today() => TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(_timeProvider.UtcNow, DateTimeKind.Utc), CentralTime).Date;

        // Windows without ICU knows the zone only by its Windows name.
        private static readonly TimeZoneInfo CentralTime =
            TimeZoneInfo.TryFindSystemTimeZoneById("America/Chicago", out var zone)
                ? zone
                : TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time");

        /// <summary>
        /// The calendar day of <paramref name="value"/> as UTC midnight. The client sends plain dates such as
        /// "2026-12-15", so the day is kept as written rather than shifted by a time zone.
        /// </summary>
        private static DateTime ToUtcDate(DateTime value)
        {
            var day = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;
            return DateTime.SpecifyKind(day.Date, DateTimeKind.Utc);
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static void AddIfTooLong(List<string> errors, string? value, int max, string label)
        {
            if (value != null && value.Length > max)
            {
                errors.Add($"{label} must be {max} characters or less.");
            }
        }
    }
}
