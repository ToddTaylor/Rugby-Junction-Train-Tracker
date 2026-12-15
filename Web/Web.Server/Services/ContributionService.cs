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
    /// is recorded; IsActive is not changed. Admins and Custodians are exempt.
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

        public Task<bool> DeleteAsync(int id) => _repository.DeleteAsync(id);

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

        public async Task<bool> IsAccessLapsedAsync(User user)
        {
            if (IsExempt(user))
            {
                return false;
            }

            return (await GetSummaryAsync(user)).Status == ContributionAccessStatus.Lapsed;
        }

        /// <summary>
        /// Admins and Custodians run the tracker, so they need no contribution for access.
        /// </summary>
        public static bool IsExempt(User user) =>
            ServerSupportUsers.HasRole(user, RoleNames.Admin) || ServerSupportUsers.HasRole(user, RoleNames.Custodian);

        /// <summary>
        /// <see cref="Summarize"/>, except that an exempt user's status is Exempt with no end date.
        /// </summary>
        public static ContributionSummaryDTO SummarizeForUser(User user, IEnumerable<Contribution> contributions, DateTime todayUtc)
        {
            var summary = Summarize(contributions, todayUtc);
            if (IsExempt(user))
            {
                summary.Status = ContributionAccessStatus.Exempt;
                summary.AccessUntil = null;
                summary.HostedBeaconName = null;
                summary.HostingSince = null;
            }

            return summary;
        }

        /// <summary>
        /// Works out a user's access from their contributions. The best grant wins, in this order: hosting a beacon
        /// in service, no expiration, an end date still to come (Current, then DueSoon), hosting a beacon that is
        /// disabled or removed, an end date that has passed (Lapsed), and finally None. A beacon host whose hosting
        /// has ended counts as access until the day it ended.
        /// </summary>
        public static ContributionSummaryDTO Summarize(IEnumerable<Contribution> contributions, DateTime todayUtc)
        {
            var list = contributions.ToList();
            var today = todayUtc.Date;

            var summary = new ContributionSummaryDTO
            {
                Count = list.Count,
                MoneyTotal = list.Where(c => c.Kind == ContributionKind.Money).Sum(c => c.Amount ?? 0),
                HardwareCount = list.Count(c => c.Kind == ContributionKind.Hardware),
                HardwareValueTotal = list.Where(c => c.Kind == ContributionKind.Hardware).Sum(c => c.Amount ?? 0),
                HostFinderCount = list.Count(c => c.Kind == ContributionKind.HostFinder),
                OtherCount = list.Count(c => c.Kind == ContributionKind.Other),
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

            if (list.Any(c => c.AccessGrant == ContributionAccessGrant.NoExpiration))
            {
                summary.Status = ContributionAccessStatus.NoExpiration;
                return summary;
            }

            var endDates = list
                .Select(EffectiveAccessUntil)
                .Where(d => d.HasValue)
                .Select(d => d!.Value.Date)
                .ToList();
            DateTime? lastDay = endDates.Count > 0 ? endDates.Max() : null;

            if (lastDay.HasValue && lastDay.Value >= today)
            {
                summary.AccessUntil = lastDay;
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
            }

            return summary;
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

            var amount = kind is ContributionKind.HostFinder or ContributionKind.BeaconHost ? null : input.Amount;
            var paymentMethod = kind == ContributionKind.Money ? Clean(input.PaymentMethod) : null;
            var beaconId = kind is ContributionKind.HostFinder or ContributionKind.BeaconHost ? input.BeaconID : null;
            // For host finders and beacon hosts the beacon says where the host is, so there is no description.
            var description = kind is ContributionKind.HostFinder or ContributionKind.BeaconHost ? null : Clean(input.Description);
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

        private DateTime Today() => _timeProvider.UtcNow.Date;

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
