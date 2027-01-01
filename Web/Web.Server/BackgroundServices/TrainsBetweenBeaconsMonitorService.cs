using Microsoft.AspNetCore.SignalR;
using Web.Server.Hubs;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.Server.BackgroundServices
{
    /// <summary>
    /// Works out the trains between beacons every 30 seconds and sends TrainsBetweenBeaconsUpdate to every open map
    /// when they change. It runs on a timer because most changes come from time passing, not from a reading.
    /// </summary>
    public class TrainsBetweenBeaconsMonitorService : BackgroundService
    {
        private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ITrainsBetweenBeaconsStore _store;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ILogger<TrainsBetweenBeaconsMonitorService> _logger;

        public TrainsBetweenBeaconsMonitorService(
            IServiceScopeFactory scopeFactory,
            ITrainsBetweenBeaconsStore store,
            IHubContext<NotificationHub> hubContext,
            ILogger<TrainsBetweenBeaconsMonitorService> logger)
        {
            _scopeFactory = scopeFactory;
            _store = store;
            _hubContext = hubContext;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CheckOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Could not work out the trains between beacons.");
                }

                await Task.Delay(CheckInterval, stoppingToken);
            }
        }

        public async Task CheckOnceAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var services = scope.ServiceProvider;

            var beaconRailroads = (await services.GetRequiredService<IBeaconRailroadService>().GetAllAsync()).ToList();
            var map = _store.GetNeighborMap(beaconRailroads);

            var lookback = TrainsBetweenBeaconsCalculator.GetLookback(map);
            var mapPins = (await services.GetRequiredService<IMapPinService>().GetMapPinsAsync((int)Math.Ceiling(lookback.TotalMinutes))).ToList();
            var histories = await services.GetRequiredService<IMapPinHistoryRepository>()
                .GetByOriginalMapPinIdsAsync(mapPins.Select(mp => mp.ID).ToList());

            var trains = TrainsBetweenBeaconsCalculator.Calculate(
                mapPins, histories, beaconRailroads, map, services.GetRequiredService<ITimeProvider>().UtcNow);

            if (_store.Replace(trains) is { } update)
            {
                await _hubContext.Clients.All.SendAsync(NotificationMethods.TrainsBetweenBeaconsUpdate, update, cancellationToken);
            }
        }
    }
}
