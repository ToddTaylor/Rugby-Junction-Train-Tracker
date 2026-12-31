using Microsoft.EntityFrameworkCore;
using Web.Server.Data;

namespace Web.Server.Services
{
    public class RecordCleanupService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<RecordCleanupService> _logger;
        private readonly TimeSpan _cleanupInterval = TimeSpan.FromHours(1);

        public RecordCleanupService(IServiceScopeFactory scopeFactory, ILogger<RecordCleanupService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        /// <summary>
        /// Runs a cleanup once an hour. A failed cleanup is logged and the next one runs on schedule. An unhandled
        /// exception here would stop the whole web host.
        /// </summary>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var dbContext = scope.ServiceProvider.GetRequiredService<TelemetryDbContext>();
                    await CleanUpOnceAsync(dbContext, DateTime.UtcNow, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Record cleanup failed.");
                }

                await Task.Delay(_cleanupInterval, stoppingToken);
            }
        }

        /// <summary>
        /// Deletes telemetry and map pins older than 12 hours, map pin history older than 48 hours, map pin merge
        /// records older than 30 days, and tracked pins and sign-in tokens that have expired.
        /// </summary>
        protected internal static async Task CleanUpOnceAsync(TelemetryDbContext dbContext, DateTime utcNow, CancellationToken cancellationToken)
        {
            var expirationTime12Hours = utcNow.AddHours(-12);
            var expirationTime48Hours = utcNow.AddHours(-48);
            var expirationTime30Days = utcNow.AddDays(-30);

            // Each table is cleaned by one DELETE, without loading the rows. Rows that belong to a deleted map pin
            // (its addresses and tracked pins) are deleted by the database's cascades.
            await dbContext.Telemetries.Where(t => t.LastUpdate < expirationTime12Hours).ExecuteDeleteAsync(cancellationToken);
            await dbContext.MapPins.Where(mp => mp.LastUpdate < expirationTime12Hours).ExecuteDeleteAsync(cancellationToken);
            await dbContext.MapPinHistories.Where(mph => mph.LastUpdate < expirationTime48Hours).ExecuteDeleteAsync(cancellationToken);
            await dbContext.MapPinMerges.Where(m => m.CreatedAt < expirationTime30Days).ExecuteDeleteAsync(cancellationToken);
            await dbContext.UserTrackedPins.Where(utp => utp.ExpiresUtc <= utcNow).ExecuteDeleteAsync(cancellationToken);
            await dbContext.AuthTokens.Where(token => token.ExpiresUtc < utcNow).ExecuteDeleteAsync(cancellationToken);
        }
    }
}
