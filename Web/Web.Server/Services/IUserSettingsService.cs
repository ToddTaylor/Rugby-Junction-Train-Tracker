using Web.Server.DTOs;

namespace Web.Server.Services
{
    public interface IUserSettingsService
    {
        /// <summary>
        /// The user's settings; every setting the user never chose is null.
        /// </summary>
        Task<UserSettingsDTO> GetAsync(int userId);

        /// <summary>
        /// Saves the settings that are not null, leaves the others as they are, and returns all of them.
        /// </summary>
        Task<UserSettingsDTO> UpdateAsync(int userId, UserSettingsDTO changes);
    }
}
