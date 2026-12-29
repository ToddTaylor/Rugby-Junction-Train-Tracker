using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public interface IUserTrackedPinRepository
    {
        Task<UserTrackedPin?> GetByIdAsync(int id);
        Task<IEnumerable<UserTrackedPin>> GetByUserIdAsync(int userId);
        Task<UserTrackedPin?> GetByUserAndMapPinAsync(int userId, int mapPinId);
        Task<IEnumerable<UserTrackedPin>> GetByMapPinIdAsync(int mapPinId);
        Task<IEnumerable<UserTrackedPin>> GetByShareCodeAsync(string shareCode);

        /// <summary>
        /// Adds the tracked pin, replacing any row the user already has for that map pin, expired or not, so a user
        /// never has two rows for one map pin.
        /// </summary>
        Task<UserTrackedPin> AddAsync(UserTrackedPin trackedPin);
        Task UpdateAsync(UserTrackedPin trackedPin);
        Task DeleteAsync(int id);
        Task DeleteByUserAndMapPinAsync(int userId, int mapPinId);
        Task<IEnumerable<UserTrackedPin>> GetExpiredAsync(DateTime nowUtc);
        Task DeleteExpiredAsync();

        /// <summary>
        /// Moves the active tracked pins of one map pin to another when the two are merged. A user who tracked both
        /// keeps one row, and expired rows on either map pin are deleted.
        /// </summary>
        Task UpdateMapPinIdAsync(int oldMapPinId, int newMapPinId);

        /// <summary>
        /// Sets the saved beacon and subdivision of every tracked pin on the map pin, and returns the
        /// tracked pins that changed.
        /// </summary>
        Task<IReadOnlyList<UserTrackedPin>> UpdateLocationByMapPinIdAsync(int mapPinId, int beaconId, int subdivisionId);
    }
}
