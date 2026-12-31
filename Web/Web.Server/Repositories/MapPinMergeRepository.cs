using Microsoft.EntityFrameworkCore;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Providers;

namespace Web.Server.Repositories
{
    public class MapPinMergeRepository : IMapPinMergeRepository
    {
        private readonly TelemetryDbContext _context;
        private readonly ITimeProvider _timeProvider;

        public MapPinMergeRepository(TelemetryDbContext context, ITimeProvider timeProvider)
        {
            _context = context;
            _timeProvider = timeProvider;
        }

        public async Task AddAsync(MapPinMerge merge)
        {
            merge.CreatedAt = merge.LastUpdate = _timeProvider.UtcNow;
            _context.MapPinMerges.Add(merge);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch
            {
                // The context is shared with the rest of the reading's processing, whose saves would
                // otherwise try to add this record again.
                _context.Entry(merge).State = EntityState.Detached;
                throw;
            }
        }

        public async Task<(List<MapPinMerge> Items, int TotalCount)> GetPageAsync(int page, int pageSize)
        {
            var totalCount = await _context.MapPinMerges.CountAsync();
            var items = await _context.MapPinMerges
                .AsNoTracking()
                .OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.ID)
                .Skip(page * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }

        public async Task<bool> GetMovementMergeEnabledAsync()
        {
            var configuration = await _context.MapPinMergeConfigurations.AsNoTracking().OrderBy(c => c.ID).FirstOrDefaultAsync()
                ?? new MapPinMergeConfiguration();

            return configuration.MovementMergeEnabled;
        }

        public async Task SetMovementMergeEnabledAsync(bool enabled)
        {
            var configuration = await _context.MapPinMergeConfigurations.OrderBy(c => c.ID).FirstOrDefaultAsync();
            if (configuration == null)
            {
                configuration = new MapPinMergeConfiguration { CreatedAt = _timeProvider.UtcNow };
                _context.MapPinMergeConfigurations.Add(configuration);
            }

            configuration.MovementMergeEnabled = enabled;
            configuration.LastUpdate = _timeProvider.UtcNow;
            await _context.SaveChangesAsync();
        }
    }
}
