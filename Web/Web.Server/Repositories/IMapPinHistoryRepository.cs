using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public interface IMapPinHistoryRepository
    {
        Task<IEnumerable<MapPinHistory>> GetByBeaconIdAsync(int beaconId, int? subdivisionId = null, int? limit = null);
        Task<MapPinHistory?> GetByOriginalMapPinIdAsync(int mapPinId);
        /// <summary>The records of several map pins: one for each stay of a train at a beacon.</summary>
        Task<List<MapPinHistory>> GetByOriginalMapPinIdsAsync(IReadOnlyCollection<int> mapPinIds);
        Task<IEnumerable<MapPinHistory>> GetLatestPerBeaconAsync();
        Task<MapPinHistory> AddAsync(MapPinHistory mapPinHistory);
        Task<MapPinHistory> UpdateAsync(MapPinHistory mapPinHistory);
            Task DeleteByOriginalMapPinIdAsync(int mapPinId);
    }
}
