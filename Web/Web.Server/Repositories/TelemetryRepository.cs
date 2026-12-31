using Microsoft.EntityFrameworkCore;
using Web.Server.Data;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Providers;
using System.Linq.Expressions;

namespace Web.Server.Repositories
{
    public class TelemetryRepository : ITelemetryRepository
    {
        private readonly TelemetryDbContext _context;
        private readonly ITimeProvider _timeProvider;

        public TelemetryRepository(TelemetryDbContext context, ITimeProvider timeProvider)
        {
            _context = context;
            _timeProvider = timeProvider;
        }

        public async Task<Telemetry> AddAsync(Telemetry telemetry)
        {

            telemetry.Beacon = null;

            _context.Telemetries.Add(telemetry);
            await _context.SaveChangesAsync();

            return await _context.Telemetries
                .Include(t => t.Beacon)
                .ThenInclude(b => b.BeaconRailroads)
                .ThenInclude(br => br.Subdivision)
                .FirstAsync(t => t.ID == telemetry.ID);
        }

        public async Task<(List<Telemetry> Items, int TotalCount)> GetPageAsync(TelemetryLogQuery query)
        {
            var matching = _context.Telemetries.AsNoTracking();

            if (query.BeaconNames.Count > 0)
            {
                matching = matching.Where(t => query.BeaconNames.Contains(t.Beacon.Name));
            }
            if (query.Sources.Count > 0)
            {
                matching = matching.Where(t => query.Sources.Contains(t.Source));
            }
            if (query.AddressIDs.Count > 0)
            {
                matching = matching.Where(t => query.AddressIDs.Contains(t.AddressID));
            }
            if (query.TrainIDs.Count > 0)
            {
                matching = matching.Where(t => t.TrainID != null && query.TrainIDs.Contains(t.TrainID.Value));
            }
            if (query.MapPinIDs.Count > 0)
            {
                matching = matching.Where(t => t.MapPinID != null && query.MapPinIDs.Contains(t.MapPinID.Value));
            }

            var totalCount = await matching.CountAsync();

            var pageSize = Math.Clamp(query.PageSize, 1, TelemetryLogQuery.MaxPageSize);
            var page = Math.Clamp(query.Page, 0, int.MaxValue / TelemetryLogQuery.MaxPageSize);
            var items = await Sort(matching, query)
                .Skip(page * pageSize)
                .Take(pageSize)
                .Include(t => t.Beacon)
                .ToListAsync();

            return (items, totalCount);
        }

        /// <summary>
        /// Rows that sort the same are listed newest first, so that no row moves between pages.
        /// </summary>
        private static IQueryable<Telemetry> Sort(IQueryable<Telemetry> telemetries, TelemetryLogQuery query)
        {
            IOrderedQueryable<Telemetry> By<TKey>(Expression<Func<Telemetry, TKey>> key) =>
                query.Descending ? telemetries.OrderByDescending(key) : telemetries.OrderBy(key);

            return query.SortBy switch
            {
                "beaconName" => By(t => t.Beacon.Name).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                "mapPinID" => By(t => t.MapPinID).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                "addressID" => By(t => t.AddressID).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                "trainID" => By(t => t.TrainID).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                "moving" => By(t => t.Moving).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                // SQLite stores decimals as text, which would sort 100 before 90.
                "brakePipePressure" => By(t => (double?)t.BrakePipePressure).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                "source" => By(t => t.Source).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                "discarded" => By(t => t.Discarded).ThenByDescending(t => t.LastUpdate).ThenByDescending(t => t.ID),
                _ => By(t => t.LastUpdate).ThenByDescending(t => t.ID),
            };
        }

        public async Task<List<string>> GetBeaconNamesAsync()
        {
            return await _context.Beacons
                .Where(b => b.Telemetries.Any())
                .Select(b => b.Name)
                .Distinct()
                .OrderBy(name => name)
                .ToListAsync();
        }

        public async Task<Telemetry?> GetByIdAsync(int id)
        {
            return await _context.Telemetries
                .Include(t => t.Beacon)
                .ThenInclude(b => b.BeaconRailroads)
                .ThenInclude(br => br.Subdivision)
                .FirstOrDefaultAsync(t => t.ID == id);
        }

        public async Task<Telemetry> UpdateAsync(Telemetry telemetry)
        {
            var existingTelemetry = await _context.Telemetries.FindAsync(telemetry.ID);
            if (existingTelemetry == null)
            {
                throw new KeyNotFoundException("Telemetry not found.");
            }

            existingTelemetry.Beacon = telemetry.Beacon;
            existingTelemetry.AddressID = telemetry.AddressID;
            existingTelemetry.TrainID = telemetry.TrainID;
            existingTelemetry.BrakePipePressure = telemetry.BrakePipePressure;
            existingTelemetry.Moving = telemetry.Moving;
            existingTelemetry.Source = telemetry.Source;
            existingTelemetry.Discarded = telemetry.Discarded;
            existingTelemetry.Note = telemetry.Note;
            existingTelemetry.DiscardReason = telemetry.DiscardReason;
            existingTelemetry.MapPinID = telemetry.MapPinID;
            existingTelemetry.LastUpdate = telemetry.LastUpdate;

            await _context.SaveChangesAsync();
            return existingTelemetry;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var telemetry = await _context.Telemetries.FindAsync(id);
            if (telemetry == null)
            {
                return false;
            }

            _context.Telemetries.Remove(telemetry);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<Telemetry?> GetRecentWithinTimeOffsetAsync(int trainId, int beaconId, int railroadId, DateTime sinceUtc)
        {
            return await _context.Telemetries
                .Where(t => t.TrainID == trainId
                    && t.BeaconID == beaconId
                    && t.CreatedAt >= sinceUtc
                    && t.Beacon.BeaconRailroads.Any(br => br.BeaconID == t.BeaconID && br.Subdivision.RailroadID == railroadId)
                    && t.Discarded == false)
                .OrderByDescending(t => t.CreatedAt)
                .FirstOrDefaultAsync();
        }

        public async Task<List<Telemetry>> GetRecentsWithinTimeOffsetAsync(int addressId, int railroadId, DateTime sinceUtc)
        {
            return await _context.Telemetries
                .Where(t => t.AddressID == addressId
                    && t.CreatedAt >= sinceUtc
                    && t.Beacon.BeaconRailroads.Any(br => br.Subdivision.RailroadID == railroadId)
                    && t.Discarded == false)
                .Include(t => t.Beacon)
                    .ThenInclude(b => b.BeaconRailroads)
                    .ThenInclude(br => br.Subdivision)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();
        }

        public async Task<List<Telemetry>> GetRecentsForMapPinAsync(int mapPinId, DateTime sinceUtc)
        {
            return await _context.Telemetries
                .Where(t => t.MapPinID == mapPinId
                    && t.CreatedAt >= sinceUtc
                    && t.Discarded == false)
                .Include(t => t.Beacon)
                    .ThenInclude(b => b.BeaconRailroads)
                    .ThenInclude(br => br.Subdivision)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();
        }

        public async Task<List<Telemetry>> GetRecentsDiscardedForAddressAsync(int addressId, string discardReason, DateTime sinceUtc)
        {
            return await _context.Telemetries
                .Where(t => t.AddressID == addressId
                    && t.CreatedAt >= sinceUtc
                    && t.Discarded == true
                    && t.DiscardReason == discardReason)
                .Include(t => t.Beacon)
                    .ThenInclude(b => b.BeaconRailroads)
                    .ThenInclude(br => br.Subdivision)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();
        }

        public async Task SetMapPinAsync(int telemetryId, int mapPinId)
        {
            var telemetry = await _context.Telemetries.FindAsync(telemetryId);
            if (telemetry == null)
            {
                return;
            }

            telemetry.MapPinID = mapPinId;
            await _context.SaveChangesAsync();
        }

        public async Task ReassignMapPinAsync(int fromMapPinId, int toMapPinId)
        {
            var telemetries = await _context.Telemetries
                .Where(t => t.MapPinID == fromMapPinId)
                .ToListAsync();

            foreach (var telemetry in telemetries)
            {
                telemetry.MapPinID = toMapPinId;
            }

            await _context.SaveChangesAsync();
        }

        public async Task<Telemetry?> GetMostRecentByAddressAsync(int addressId)
        {
            return await _context.Telemetries
                .Where(t => t.AddressID == addressId && t.Discarded == false)
                .Include(t => t.Beacon)
                    .ThenInclude(b => b.BeaconRailroads)
                    .ThenInclude(br => br.Subdivision)
                .OrderByDescending(t => t.CreatedAt)
                .FirstOrDefaultAsync();
        }

        public async Task<List<Telemetry>> GetRecentsForTrainWithinTimeOffsetAsync(int trainId, int railroadId, DateTime sinceUtc)
        {
            return await _context.Telemetries
                .Where(t => t.TrainID == trainId
                    && t.CreatedAt >= sinceUtc
                    && t.Beacon.BeaconRailroads.Any(br => br.Subdivision.RailroadID == railroadId)
                    && t.Discarded == false)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();
        }
    }
}
