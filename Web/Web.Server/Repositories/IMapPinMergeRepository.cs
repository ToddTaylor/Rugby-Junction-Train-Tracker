using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public interface IMapPinMergeRepository
    {
        Task AddAsync(MapPinMerge merge);

        /// <summary>One zero-based page of merges, newest first, and how many there are in all.</summary>
        Task<(List<MapPinMerge> Items, int TotalCount)> GetPageAsync(int page, int pageSize);

        Task<bool> GetMovementMergeEnabledAsync();

        Task SetMovementMergeEnabledAsync(bool enabled);
    }
}
