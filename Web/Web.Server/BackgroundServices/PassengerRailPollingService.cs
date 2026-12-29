using System.Diagnostics;
using Web.Server.Entities;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.Server.BackgroundServices
{
    /// <summary>
    /// Polls the passenger rail provider for each tracked Amtrak train number every
    /// <see cref="AmtrakPollingConfiguration.PollIntervalSeconds"/>, and turns the reports into passenger map pins.
    /// The provider has no push feed (no webhook or socket), so polling is the only way to hear about new positions.
    /// </summary>
    public class PassengerRailPollingService : BackgroundService
    {
        private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(AmtrakPollingLimits.DefaultIntervalSeconds);
        private static readonly TimeSpan MinimumDelay = TimeSpan.FromSeconds(1);

        /// <summary>A report whose GPS time is at least this old is taken off the map.</summary>
        public static readonly TimeSpan StaleThreshold = TimeSpan.FromMinutes(15);

        /// <summary>The waits before each retry of a failed request.</summary>
        protected virtual IReadOnlyList<TimeSpan> RetryDelays { get; } = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<PassengerRailPollingService> _logger;

        public PassengerRailPollingService(IServiceScopeFactory scopeFactory, ILogger<PassengerRailPollingService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var interval = DefaultPollInterval;
                var stopwatch = Stopwatch.StartNew();

                try
                {
                    interval = await PollOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Passenger rail polling cycle failed.");
                }

                try
                {
                    await Task.Delay(NextDelay(interval, stopwatch.Elapsed), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>
        /// The wait before the next poll, so polls start one interval apart however long a poll takes.
        /// </summary>
        public static TimeSpan NextDelay(TimeSpan interval, TimeSpan pollDuration)
        {
            var remaining = interval - pollDuration;
            return remaining < MinimumDelay ? MinimumDelay : remaining;
        }

        /// <summary>
        /// Polls every tracked train once and returns the configured interval.
        /// </summary>
        protected async Task<TimeSpan> PollOnceAsync(CancellationToken stoppingToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var configRepository = scope.ServiceProvider.GetRequiredService<IAmtrakPollingConfigurationRepository>();
            var trackedTrainRepository = scope.ServiceProvider.GetRequiredService<IAmtrakTrackedTrainRepository>();
            var passengerMapPinService = scope.ServiceProvider.GetRequiredService<IPassengerMapPinService>();
            var providerClient = scope.ServiceProvider.GetRequiredService<IPassengerRailProviderClient>();

            var config = await configRepository.GetAsync()
                ?? await configRepository.UpsertAsync(AmtrakPollingLimits.DefaultIntervalSeconds);
            var interval = TimeSpan.FromSeconds(Math.Clamp(
                config.PollIntervalSeconds,
                AmtrakPollingLimits.MinIntervalSeconds,
                AmtrakPollingLimits.MaxIntervalSeconds));

            var trackedTrains = (await trackedTrainRepository.GetActiveAsync()).ToList();
            if (trackedTrains.Count == 0)
            {
                _logger.LogDebug("PassengerRailPollingService idle: no configured Amtrak train numbers.");
                return interval;
            }

            // One request per tracked train. Amtraker's all-trains response is over 1 MB, while one train is
            // a few KB to about 25 KB, so asking for each tracked train moves far less data at the 25-train limit.
            foreach (var trackedTrain in trackedTrains)
            {
                var snapshots = await FetchWithRetryAsync(providerClient, trackedTrain.TrainNumber, stoppingToken);
                if (snapshots == null)
                {
                    // The provider could not be reached, which says nothing about the train. Its pin stays until
                    // the last report is too old to show.
                    await passengerMapPinService.DeleteStaleAsync(trackedTrain.TrainNumber, DateTime.UtcNow - StaleThreshold);
                    continue;
                }

                if (!snapshots.Any())
                {
                    await passengerMapPinService.DeleteByTrainNumberAsync(trackedTrain.TrainNumber);
                    continue;
                }

                var snapshotList = snapshots.ToList();
                await passengerMapPinService.DeleteMissingRunsAsync(
                    trackedTrain.TrainNumber,
                    snapshotList.Select(s => s.TrainId).ToList());

                foreach (var snapshot in snapshotList)
                {
                    var isStale = DateTime.UtcNow - snapshot.UpdatedAtUtc >= StaleThreshold;
                    if (isStale)
                    {
                        await passengerMapPinService.DeleteByTrainIdAsync(snapshot.TrainId);
                        continue;
                    }

                    await passengerMapPinService.UpsertAsync(new PassengerMapPin
                    {
                        Provider = snapshot.Provider,
                        RouteName = snapshot.RouteName,
                        TrainNum = snapshot.TrainNum,
                        TrainId = snapshot.TrainId,
                        Heading = snapshot.Heading,
                        Latitude = snapshot.Latitude,
                        Longitude = snapshot.Longitude,
                        Velocity = snapshot.Velocity,
                        NextStationCode = snapshot.NextStationCode,
                        UpdatedAt = snapshot.UpdatedAtUtc,
                        IsStale = false
                    });
                }
            }

            return interval;
        }

        /// <summary>
        /// The provider's reports for the train, empty when it lists none, or null when every attempt failed.
        /// </summary>
        private async Task<IEnumerable<PassengerProviderTrainSnapshot>?> FetchWithRetryAsync(IPassengerRailProviderClient providerClient, string trainNumber, CancellationToken stoppingToken)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return await providerClient.GetTrainsAsync(trainNumber, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    if (attempt >= RetryDelays.Count)
                    {
                        _logger.LogWarning(ex, "Amtraker request failed for train {TrainNumber} after retries.", trainNumber);
                        return null;
                    }

                    _logger.LogWarning(ex, "Amtraker request failed for train {TrainNumber}; retrying in {DelaySeconds} seconds.", trainNumber, RetryDelays[attempt].TotalSeconds);
                    await Task.Delay(RetryDelays[attempt], stoppingToken);
                }
            }
        }
    }
}
