using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public interface IContributionRepository
    {
        /// <summary>
        /// Every contribution, newest first, with its user, beacon (and the beacon's railroads) and recorder loaded.
        /// </summary>
        Task<List<Contribution>> GetAllAsync();

        /// <summary>
        /// One user's contributions, newest first, loaded as in <see cref="GetAllAsync"/>.
        /// </summary>
        Task<List<Contribution>> GetByUserIdAsync(int userId);

        Task<Contribution?> GetByIdAsync(int id);

        Task<Contribution> AddAsync(Contribution contribution);

        /// <summary>
        /// Saves every field of <paramref name="contribution"/> but its user. Returns null when it no longer exists.
        /// </summary>
        Task<Contribution?> UpdateAsync(Contribution contribution);

        Task<bool> DeleteAsync(int id);
    }
}
