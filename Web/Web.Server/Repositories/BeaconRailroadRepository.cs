using Microsoft.EntityFrameworkCore;
using Web.Server.Entities;
using Web.Server.Providers;

namespace Web.Server.Repositories
{
    public class BeaconRailroadRepository : IBeaconRailroadRepository
    {
        private readonly Data.TelemetryDbContext _context;
        private readonly ITimeProvider _timeProvider;

        public BeaconRailroadRepository(Data.TelemetryDbContext context, ITimeProvider timeProvider)
        {
            _context = context;
            _timeProvider = timeProvider;
        }

        public async Task<BeaconRailroad> AddAsync(BeaconRailroad beaconRailroad)
        {
            beaconRailroad.CreatedAt = _timeProvider.UtcNow;
            beaconRailroad.LastUpdate = beaconRailroad.CreatedAt;

            _context.BeaconRailroads.Add(beaconRailroad);
            await _context.SaveChangesAsync();
            return await GetByIdAsync(beaconRailroad.BeaconID, beaconRailroad.SubdivisionID);
        }

        public async Task<IEnumerable<BeaconRailroad>> GetAllAsync(bool includeDisabled = false)
        {
            return await _context.BeaconRailroads
                .Where(br => includeDisabled || br.Enabled)
                .Include(br => br.Beacon)
                .Include(br => br.Subdivision)
                .ThenInclude(s => s.Railroad)
                .OrderByDescending(br => br.LastUpdate)
                .ToListAsync();
        }

        public async Task<BeaconRailroad?> GetByIdAsync(int beaconId, int subdivisionId)
        {
            return await _context.BeaconRailroads
                .Include(br => br.Beacon)
                .Include(br => br.Subdivision)
                .ThenInclude(s => s.Railroad)
                .FirstOrDefaultAsync(br => br.BeaconID == beaconId && br.SubdivisionID == subdivisionId);
        }

        public async Task<BeaconRailroad> UpdateAsync(BeaconRailroad beaconRailroad)
        {
            var existing = await _context.BeaconRailroads
                .FirstOrDefaultAsync(br => br.BeaconID == beaconRailroad.BeaconID && br.SubdivisionID == beaconRailroad.SubdivisionID);

            if (existing == null)
            {
                throw new KeyNotFoundException("BeaconRailroad not found.");
            }

            existing.Direction = beaconRailroad.Direction;
            existing.Latitude = beaconRailroad.Latitude;
            existing.Longitude = beaconRailroad.Longitude;
            existing.Milepost = beaconRailroad.Milepost;
            existing.MultipleTracks = beaconRailroad.MultipleTracks;
            existing.TelemetryStaleHoursOverride = beaconRailroad.TelemetryStaleHoursOverride;
            // LastUpdate is reserved for actual health-check pings (BeaconService.UpdateBeaconHealthAsync)
            // and is the sole signal the health service uses to determine online/offline. Bumping it here
            // on ordinary metadata edits would spuriously revive an offline beacon railroad as "online".

            await _context.SaveChangesAsync();

            // Re-query with all necessary includes for a fully hydrated object
            return await GetByIdAsync(beaconRailroad.BeaconID, beaconRailroad.SubdivisionID);
        }

        /// <summary>
        /// Advances LastUpdate on every beacon railroad row belonging to one physical beacon.
        ///
        /// LastUpdate is the sole signal the health service reads to decide online or offline, and it
        /// describes the radio rather than the track. A beacon that reports a train proves the radio
        /// is alive for every subdivision through the location, so all of its rows are stamped
        /// together. Stamping only the detected subdivision would let the other rows of a junction
        /// beacon age past the health cutoff and report offline while the radio is demonstrably
        /// transmitting. TelemetryStale stays per subdivision, since that measures train traffic on
        /// a given subdivision rather than radio health.
        /// </summary>
        public async Task TouchBeaconHealthAsync(int beaconId, DateTime timestampUtc)
        {
            var rows = await _context.BeaconRailroads
                .Where(br => br.BeaconID == beaconId)
                .ToListAsync();

            foreach (var row in rows)
            {
                row.LastUpdate = timestampUtc;
            }

            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Sets Enabled and leaves every other setting as it is. LastUpdate is not touched, for the
        /// same reason as in UpdateAsync.
        /// </summary>
        public async Task<BeaconRailroad?> SetEnabledAsync(int beaconId, int subdivisionId, bool enabled)
        {
            var existing = await _context.BeaconRailroads
                .FirstOrDefaultAsync(br => br.BeaconID == beaconId && br.SubdivisionID == subdivisionId);

            if (existing == null)
            {
                return null;
            }

            if (existing.Enabled != enabled)
            {
                existing.Enabled = enabled;
                await _context.SaveChangesAsync();
            }

            return await GetByIdAsync(beaconId, subdivisionId);
        }

        public async Task<bool> DeleteAsync(int beaconId, int railroadId)
        {
            var beaconRailroad = await _context.BeaconRailroads
                .FirstOrDefaultAsync(br => br.BeaconID == beaconId && br.SubdivisionID == railroadId);

            if (beaconRailroad == null)
            {
                return false;
            }

            _context.BeaconRailroads.Remove(beaconRailroad);
            await _context.SaveChangesAsync();
            return true;
        }
    }
}
