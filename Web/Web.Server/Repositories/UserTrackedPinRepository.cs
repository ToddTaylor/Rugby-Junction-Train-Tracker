using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Web.Server.Data;
using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public class UserTrackedPinRepository : IUserTrackedPinRepository
    {
        /// <summary>
        /// SQLite's extended error code for a broken unique index (SQLITE_CONSTRAINT_UNIQUE).
        /// </summary>
        private const int SqliteUniqueConstraintError = 2067;

        private const int MaxSaveAttempts = 3;

        private readonly TelemetryDbContext _context;

        public UserTrackedPinRepository(TelemetryDbContext context)
        {
            _context = context;
        }

        public async Task<UserTrackedPin?> GetByIdAsync(int id)
        {
            return await _context.UserTrackedPins.FindAsync(id);
        }

        public async Task<IEnumerable<UserTrackedPin>> GetByUserIdAsync(int userId)
        {
            return await _context.UserTrackedPins
                .Include(utp => utp.MapPin)
                .Where(utp => utp.UserId == userId && utp.ExpiresUtc > DateTime.UtcNow)
                .ToListAsync();
        }

        public async Task<UserTrackedPin?> GetByUserAndMapPinAsync(int userId, int mapPinId)
        {
            return await _context.UserTrackedPins
                .FirstOrDefaultAsync(utp => utp.UserId == userId && utp.MapPinId == mapPinId && utp.ExpiresUtc > DateTime.UtcNow);
        }

        public async Task<IEnumerable<UserTrackedPin>> GetByMapPinIdAsync(int mapPinId)
        {
            return await _context.UserTrackedPins
                .Where(utp => utp.MapPinId == mapPinId)
                .ToListAsync();
        }

        public async Task<IEnumerable<UserTrackedPin>> GetByShareCodeAsync(string shareCode)
        {
            if (string.IsNullOrWhiteSpace(shareCode))
            {
                return Array.Empty<UserTrackedPin>();
            }

            var normalizedShareCode = shareCode.Trim().ToUpperInvariant();

            return await _context.UserTrackedPins
                .Include(utp => utp.MapPin)
                .Where(utp => utp.MapPin != null && utp.MapPin.ShareCode == normalizedShareCode)
                .ToListAsync();
        }

        public async Task<UserTrackedPin> AddAsync(UserTrackedPin trackedPin)
        {
            await RetryOnConflictAsync(() => ReplaceAsync(trackedPin));
            return trackedPin;
        }

        private async Task ReplaceAsync(UserTrackedPin trackedPin)
        {
            var replaced = await _context.UserTrackedPins
                .Where(utp => utp.UserId == trackedPin.UserId && utp.MapPinId == trackedPin.MapPinId)
                .ToListAsync();
            _context.UserTrackedPins.RemoveRange(replaced);

            _context.UserTrackedPins.Add(trackedPin);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(UserTrackedPin trackedPin)
        {
            _context.UserTrackedPins.Update(trackedPin);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var trackedPin = await GetByIdAsync(id);
            if (trackedPin != null)
            {
                _context.UserTrackedPins.Remove(trackedPin);
                await _context.SaveChangesAsync();
            }
        }

        public async Task DeleteByUserAndMapPinAsync(int userId, int mapPinId)
        {
            var trackedPin = await GetByUserAndMapPinAsync(userId, mapPinId);
            if (trackedPin != null)
            {
                _context.UserTrackedPins.Remove(trackedPin);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<IEnumerable<UserTrackedPin>> GetExpiredAsync(DateTime nowUtc)
        {
            return await _context.UserTrackedPins
                .Where(utp => utp.ExpiresUtc <= nowUtc)
                .ToListAsync();
        }

        public async Task DeleteExpiredAsync()
        {
            var expired = await GetExpiredAsync(DateTime.UtcNow);
            if (expired.Any())
            {
                _context.UserTrackedPins.RemoveRange(expired);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<IReadOnlyList<UserTrackedPin>> UpdateLocationByMapPinIdAsync(int mapPinId, int beaconId, int subdivisionId)
        {
            var moved = await _context.UserTrackedPins
                .Where(utp => utp.MapPinId == mapPinId && (utp.BeaconID != beaconId || utp.SubdivisionID != subdivisionId))
                .ToListAsync();

            if (moved.Count == 0)
            {
                return moved;
            }

            var now = DateTime.UtcNow;
            foreach (var trackedPin in moved)
            {
                trackedPin.BeaconID = beaconId;
                trackedPin.SubdivisionID = subdivisionId;
                trackedPin.LastUpdate = now;
            }

            await _context.SaveChangesAsync();
            return moved;
        }

        public Task UpdateMapPinIdAsync(int oldMapPinId, int newMapPinId) =>
            RetryOnConflictAsync(() => MergeAsync(oldMapPinId, newMapPinId));

        /// <summary>
        /// Runs a change again, from freshly read rows, when another request changed the same user's row for the same
        /// map pin between the read and the save. A user has one row per map pin, enforced by a unique index.
        /// </summary>
        private async Task RetryOnConflictAsync(Func<Task> change)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await change();
                    return;
                }
                catch (DbUpdateException ex) when (attempt < MaxSaveAttempts && IsConflict(ex))
                {
                    foreach (var entry in _context.ChangeTracker.Entries<UserTrackedPin>().ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
            }
        }

        private static bool IsConflict(DbUpdateException ex) =>
            ex is DbUpdateConcurrencyException
            || ex.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteUniqueConstraintError };

        private async Task MergeAsync(int oldMapPinId, int newMapPinId)
        {
            var trackedPins = await _context.UserTrackedPins
                .Where(utp => utp.MapPinId == oldMapPinId || utp.MapPinId == newMapPinId)
                .ToListAsync();

            if (!trackedPins.Any(utp => utp.MapPinId == oldMapPinId))
            {
                return;
            }

            var now = DateTime.UtcNow;

            // An expired row must not decide the merged pin's symbol, or take the place of a row that is still active.
            var expired = trackedPins.Where(utp => utp.ExpiresUtc <= now).ToList();
            _context.UserTrackedPins.RemoveRange(expired);

            // Older versions could store several rows for one user and map pin, so each side may hold more than one.
            foreach (var userPins in trackedPins.Except(expired).GroupBy(utp => utp.UserId))
            {
                var newestFirst = userPins.OrderByDescending(utp => utp.ExpiresUtc).ThenByDescending(utp => utp.ID).ToList();
                var sourcePin = newestFirst.FirstOrDefault(utp => utp.MapPinId == oldMapPinId);
                var destinationPin = newestFirst.FirstOrDefault(utp => utp.MapPinId == newMapPinId);
                var keptPin = destinationPin ?? sourcePin!;

                if (sourcePin != null)
                {
                    // If both pins are tracked by the same user, keep a single tracking row
                    // and preserve the first-tracked symbol text.
                    if (!string.IsNullOrWhiteSpace(sourcePin.Symbol))
                    {
                        keptPin.Symbol = sourcePin.Symbol;
                    }

                    keptPin.MapPinId = newMapPinId;
                    keptPin.LastUpdate = now;
                }

                _context.UserTrackedPins.RemoveRange(newestFirst.Where(utp => utp != keptPin));
            }

            await _context.SaveChangesAsync();
        }
    }
}
