using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Providers;

namespace Web.Server.Repositories
{
    public class MapPinRepository : IMapPinRepository
    {
        private const string ShareCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private readonly TelemetryDbContext _context;
        private readonly ITimeProvider _timeProvider;

        public MapPinRepository(TelemetryDbContext context, ITimeProvider timeProvider)
        {
            _context = context;
            _timeProvider = timeProvider;
        }

        public async Task<MapPin?> GetByTimeThreshold(int beaconID, int railroadID, int minutesThreshold)
        {
            return await _context.MapPins
                .Where(mp => mp.BeaconID == beaconID &&
                             mp.SubdivisionId == railroadID &&
                             mp.LastUpdate >= _timeProvider.UtcNow.AddMinutes(-minutesThreshold))
                .OrderByDescending(mp => mp.LastUpdate)
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .FirstOrDefaultAsync();
        }

        /// <summary>
        /// Get MapPin by AddressID only for HOT/EOT only. (DpuTrainID is null)
        /// The addresses collection of the returned MapPin may contain addresses not queried for as all
        /// related addresses are returned.
        /// </summary>
        /// <param name="addressID">The HOT/EOT ID or the DPU ADDR value.</param>
        /// <returns>MapPin containing matching in addresses collection or null if not found.</returns>
        public async Task<MapPin?> GetByAddressIdAsync(int addressID)
        {
            var mapPin = await _context.MapPins
                .Where(mp => mp.Addresses.Any(a => a.AddressID == addressID && a.DpuTrainID == null))
                .OrderByDescending(mp => mp.LastUpdate)
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .FirstOrDefaultAsync();

            return mapPin;
        }

        /// <summary>
        /// Get every MapPin holding a HOT/EOT address (DpuTrainID is null), newest first. More than
        /// one train on a railroad can report the same address, so each can have its own MapPin.
        /// </summary>
        public async Task<List<MapPin>> GetAllByAddressIdAsync(int addressID)
        {
            return await _context.MapPins
                .Where(mp => mp.Addresses.Any(a => a.AddressID == addressID && a.DpuTrainID == null))
                .OrderByDescending(mp => mp.LastUpdate)
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .ToListAsync();
        }

        public async Task<MapPin?> GetByAddressAndTrainIdAsync(int addressID, int dpuTrainID, int minutesThreshold)
        {
            return await _context.MapPins
                .Where(mp => mp.Addresses.Any(a => a.AddressID == addressID && a.DpuTrainID == dpuTrainID) &&
                    mp.LastUpdate >= _timeProvider.UtcNow.AddMinutes(-minutesThreshold))
                .OrderByDescending(mp => mp.LastUpdate)
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .FirstOrDefaultAsync();
        }

        public async Task<MapPin?> GetByTrainIdAsync(int trainID, int minutesThreshold)
        {
            return await _context.MapPins
                .Where(mp => mp.Addresses.Any(a => a.DpuTrainID == trainID) &&
                    mp.LastUpdate >= _timeProvider.UtcNow.AddMinutes(-minutesThreshold))
                .OrderByDescending(mp => mp.LastUpdate)
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .FirstOrDefaultAsync();
        }

        public async Task<MapPin?> GetByIdAsync(int id)
        {
            return await _context.MapPins
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .FirstOrDefaultAsync(mp => mp.ID == id);
        }

        public async Task<MapPin?> GetByShareCodeAsync(string shareCode)
        {
            if (string.IsNullOrWhiteSpace(shareCode))
            {
                return null;
            }

            var normalizedShareCode = shareCode.Trim().ToUpperInvariant();

            return await _context.MapPins
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Beacon)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .FirstOrDefaultAsync(mp => mp.ShareCode == normalizedShareCode);
        }

        public async Task<IEnumerable<MapPin>> GetLatestAsync()
        {
            var mapPins = await _context.MapPins
                .Include(mp => mp.BeaconRailroad)
                    .ThenInclude(br => br.Subdivision)
                        .ThenInclude(sub => sub.Railroad)
                .GroupBy(mp => new { mp.BeaconID, mp.SubdivisionId })
                .Select(g => g.OrderByDescending(mp => mp.LastUpdate).First())
                .ToListAsync();

            return mapPins;
        }

        public async Task<IEnumerable<MapPin>> GetAllAsync(int? minutes)
        {
            if (minutes.HasValue)
            {
                return await _context.MapPins
                    .Where(mp => mp.LastUpdate >= _timeProvider.UtcNow.AddMinutes(-minutes.Value))
                    .OrderByDescending(mp => mp.LastUpdate)
                    .Include(mp => mp.Addresses)
                    .Include(mp => mp.BeaconRailroad)
                    .Include(mp => mp.BeaconRailroad.Beacon)
                    .Include(mp => mp.BeaconRailroad.Subdivision)
                    .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                    .ToListAsync();
            }
            else
            {
                return await _context.MapPins
                    .OrderByDescending(mp => mp.LastUpdate)
                    .Include(mp => mp.Addresses)
                    .Include(mp => mp.BeaconRailroad)
                    .Include(mp => mp.BeaconRailroad.Beacon)
                    .Include(mp => mp.BeaconRailroad.Subdivision)
                    .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                    .ToListAsync();
            }
        }

        public async Task<IEnumerable<MapPin>> GetAllByBeaconAsync(int beaconID, int subdivisionID, int? minutesThreshold = null)
        {
            var query = _context.MapPins
                .Where(mp => mp.BeaconID == beaconID && mp.SubdivisionId == subdivisionID);

            if (minutesThreshold.HasValue)
            {
                query = query.Where(mp => mp.LastUpdate >= _timeProvider.UtcNow.AddMinutes(-minutesThreshold.Value));
            }

            return await query
                .Include(mp => mp.Addresses)
                .Include(mp => mp.BeaconRailroad)
                .Include(mp => mp.BeaconRailroad.Subdivision)
                .Include(mp => mp.BeaconRailroad.Subdivision.Railroad)
                .ToListAsync();
        }

        public async Task<MapPin> UpsertAsync(MapPin mapPin, DateTime telemetryTimestamp)
        {
            // Find existing map pin by matching address ID(s) and subdivision.
            var mapPinBAddressIds = mapPin.Addresses
                .Select(a => a.AddressID)
                .ToList();

            var existingMapPin = _context.MapPins
                .Where(pin => pin.ID == mapPin.ID)
                .FirstOrDefault();

            if (existingMapPin == null)
            {
                mapPin.ShareCode = await EnsureShareCodeAsync(mapPin.ShareCode);
                mapPin.CreatedAt = telemetryTimestamp;
                mapPin.LastUpdate = telemetryTimestamp;

                mapPin.BeaconRailroad = null;

                _context.MapPins.Add(mapPin);
            }
            else
            {
                // Keep the existing CreatedAt to track how long pin has been at this beacon
                // Only update LastUpdate and other properties
                existingMapPin.BeaconID = mapPin.BeaconID;
                existingMapPin.SubdivisionId = mapPin.SubdivisionId;
                existingMapPin.ShareCode = string.IsNullOrWhiteSpace(mapPin.ShareCode)
                    ? await EnsureShareCodeAsync(existingMapPin.ShareCode, existingMapPin.ID)
                    : await EnsureShareCodeAsync(mapPin.ShareCode, existingMapPin.ID);
                existingMapPin.CreatedRailroadID = mapPin.CreatedRailroadID;
                existingMapPin.Direction = mapPin.Direction;
                existingMapPin.Heading = mapPin.Heading;
                existingMapPin.Moving = mapPin.Moving;
                existingMapPin.IsLocal = mapPin.IsLocal;
                existingMapPin.BeaconRailroad = mapPin.BeaconRailroad;

                // No created at update.
                existingMapPin.LastUpdate = telemetryTimestamp;

                // Update addresses collection
                existingMapPin.Addresses = mapPin.Addresses;

                _context.MapPins.Update(existingMapPin);

                mapPin = existingMapPin;
            }

            await _context.SaveChangesAsync();

            return mapPin;
        }

        private async Task<string> EnsureShareCodeAsync(string? candidate, int? existingMapPinId = null)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                var normalizedCandidate = candidate.Trim().ToUpperInvariant();
                var inUse = await _context.MapPins
                    .AnyAsync(mp => mp.ShareCode == normalizedCandidate && (!existingMapPinId.HasValue || mp.ID != existingMapPinId.Value));

                if (!inUse)
                {
                    return normalizedCandidate;
                }
            }

            while (true)
            {
                var generated = GenerateShareCode();
                var inUse = await _context.MapPins
                    .AnyAsync(mp => mp.ShareCode == generated && (!existingMapPinId.HasValue || mp.ID != existingMapPinId.Value));

                if (!inUse)
                {
                    return generated;
                }
            }
        }

        private static string GenerateShareCode()
        {
            var bytes = new byte[6];
            RandomNumberGenerator.Fill(bytes);

            var builder = new StringBuilder(bytes.Length);
            foreach (var value in bytes)
            {
                builder.Append(ShareCodeAlphabet[value % ShareCodeAlphabet.Length]);
            }

            return builder.ToString();
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var mapPin = await _context.MapPins
                .Include(mp => mp.Addresses)
                .FirstOrDefaultAsync(mp => mp.ID == id);
            if (mapPin == null)
            {
                return false;
            }

            if (mapPin.Addresses.Count > 0)
            {
                _context.Addresses.RemoveRange(mapPin.Addresses);
            }

            _context.MapPins.Remove(mapPin);
            await _context.SaveChangesAsync();
            return true;
        }
    }
}
