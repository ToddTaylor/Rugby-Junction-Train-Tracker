using Web.Server.Entities;

namespace Web.Server.Services
{
    public interface IBeaconRailroadService
    {
        Task<BeaconRailroad> AddAsync(BeaconRailroad beaconRailroad);
        Task<IEnumerable<BeaconRailroad>> GetAllAsync(bool includeDisabled = false);
        Task<BeaconRailroad?> GetByIdAsync(int beaconId, int subdivisionId);
        Task<BeaconRailroad> UpdateAsync(BeaconRailroad beaconRailroad);
        Task<ICollection<BeaconRailroad>> UpdateAsync(ICollection<BeaconRailroad> beaconRailroads);
        Task<bool> DeleteAsync(int beaconId, int railroadId);

        /// <summary>
        /// Enables or disables one beacon railroad and tells open maps at once. Returns null when it does not exist.
        /// </summary>
        Task<BeaconRailroad?> SetEnabledAsync(int beaconId, int subdivisionId, bool enabled);
        Task TouchBeaconHealthAsync(int beaconId, DateTime timestampUtc);
    }
}
