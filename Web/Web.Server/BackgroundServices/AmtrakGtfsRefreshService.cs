using Web.Server.Services;

namespace Web.Server.BackgroundServices
{
    /// <summary>
    /// Downloads Amtrak's published GTFS schedule at startup and once a day, and keeps its track lines in
    /// <see cref="IPassengerRouteShapeStore"/>. A failed download keeps the previous data and is retried sooner.
    /// Until the first download succeeds, passenger pins have no track to follow and the map moves them in a
    /// straight line along their heading instead.
    /// </summary>
    public class AmtrakGtfsRefreshService : BackgroundService
    {
        public const string HttpClientName = "AmtrakGtfs";
        public const string DefaultGtfsUrl = "https://content.amtrak.com/content/gtfs/GTFS.zip";

        private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);
        private static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IPassengerRouteShapeStore _store;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AmtrakGtfsRefreshService> _logger;

        public AmtrakGtfsRefreshService(
            IHttpClientFactory httpClientFactory,
            IPassengerRouteShapeStore store,
            IConfiguration configuration,
            ILogger<AmtrakGtfsRefreshService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _store = store;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = RefreshInterval;
                try
                {
                    await RefreshAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    delay = RetryInterval;
                    _logger.LogWarning(ex, "Could not load Amtrak's GTFS track lines; retrying in {RetryMinutes} minutes.", RetryInterval.TotalMinutes);
                }

                try
                {
                    await Task.Delay(delay, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        public async Task RefreshAsync(CancellationToken cancellationToken)
        {
            var url = _configuration["PassengerRailProviders:Amtrak:GtfsUrl"];
            if (string.IsNullOrWhiteSpace(url))
            {
                url = DefaultGtfsUrl;
            }

            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var buffer = new MemoryStream();
            await response.Content.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;

            var data = await Task.Run(() => AmtrakGtfsParser.Parse(buffer, DateTime.UtcNow), cancellationToken);
            if (data.IsEmpty)
            {
                throw new InvalidDataException("Amtrak's GTFS schedule had no track lines.");
            }

            _store.Replace(data);
            _logger.LogInformation(
                "Loaded {ShapeCount} Amtrak track lines for {TrainCount} train numbers and {StationCount} stations.",
                data.Shapes.Count,
                data.ShapeIdsByTrainNumber.Count,
                data.Stations.Count);
        }
    }
}
