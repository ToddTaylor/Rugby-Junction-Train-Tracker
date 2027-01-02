using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public interface IUserSettingsRepository
    {
        /// <summary>
        /// The user's settings, or null when the user never changed one.
        /// </summary>
        Task<UserSettings?> GetByUserIdAsync(int userId);

        Task AddAsync(UserSettings settings);

        Task UpdateAsync(UserSettings settings);
    }
}
