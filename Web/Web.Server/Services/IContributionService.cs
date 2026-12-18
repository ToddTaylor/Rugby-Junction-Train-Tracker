using Web.Server.DTOs;
using Web.Server.Enums;
using Web.Server.Entities;

namespace Web.Server.Services
{
    /// <summary>
    /// The outcome of a create or update: the saved contribution, or why it was refused.
    /// </summary>
    public sealed record ContributionSaveResult(Contribution? Contribution, IReadOnlyList<string> Errors, bool NotFound = false, bool Forbidden = false)
    {
        public static ContributionSaveResult Saved(Contribution contribution) => new(contribution, []);

        public static ContributionSaveResult Invalid(IReadOnlyList<string> errors) => new(null, errors);

        public static ContributionSaveResult Missing(string error) => new(null, [error], NotFound: true);

        public static ContributionSaveResult Refused(string error) => new(null, [error], Forbidden: true);
    }

    public interface IContributionService
    {
        Task<List<Contribution>> GetAllAsync();

        Task<List<Contribution>> GetByUserIdAsync(int userId);

        Task<Contribution?> GetByIdAsync(int id);

        /// <summary>
        /// Records a contribution for <see cref="SaveContributionDTO.UserID"/>, saved by <paramref name="recordedBy"/>.
        /// A Custodian is refused when an Admin has locked that user's contributions; so are changes and deletes.
        /// </summary>
        Task<ContributionSaveResult> CreateAsync(SaveContributionDTO input, User recordedBy);

        /// <summary>
        /// Changes a contribution. Its user stays the same.
        /// </summary>
        Task<ContributionSaveResult> UpdateAsync(int id, SaveContributionDTO input, User recordedBy);

        /// <summary>
        /// Deletes a contribution: Saved when it was deleted, NotFound, or Forbidden for a Custodian (see CreateAsync).
        /// </summary>
        Task<ContributionSaveResult> DeleteAsync(int id, User actor);

        /// <summary>
        /// The access and totals of each of <paramref name="users"/>, keyed by user ID, from one read of the contributions.
        /// Admins and Custodians are Exempt; their totals are still counted.
        /// </summary>
        Task<Dictionary<int, ContributionSummaryDTO>> GetSummariesAsync(IEnumerable<User> users);

        /// <summary>
        /// The access and totals of one user, Exempt for an Admin or Custodian.
        /// </summary>
        Task<ContributionSummaryDTO> GetSummaryAsync(User user);

        /// <summary>
        /// Why the user's access has lapsed, so sign-in is refused; null when it has not. Admins and Custodians never
        /// lapse, and a user with no contribution that sets access is not blocked.
        /// </summary>
        Task<AccessLapseReason?> GetAccessLapseAsync(User user);

        /// <summary>
        /// When and why the user's access ends, if that is within <c>ContributionService.DueSoonDays</c> days; null
        /// otherwise, and always for Admins and Custodians.
        /// </summary>
        Task<AccessEndingDTO?> GetAccessEndingAsync(User user);
    }
}
