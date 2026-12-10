using MapsterMapper;
using Microsoft.AspNetCore.SignalR;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Hubs;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.Server.Services
{
    public class BeaconRailroadService : IBeaconRailroadService
    {
        private readonly IBeaconRailroadRepository _repository;
        private readonly ITimeProvider _timeProvider;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IServerHealthService _serverHealthService;
        private readonly IMapper _mapper;

        public BeaconRailroadService(
            IBeaconRailroadRepository repository,
            ITimeProvider timeProvider,
            IHubContext<NotificationHub> hubContext,
            IServerHealthService serverHealthService,
            IMapper mapper)
        {
            _repository = repository;
            _timeProvider = timeProvider;
            _hubContext = hubContext;
            _serverHealthService = serverHealthService;
            _mapper = mapper;
        }

        public async Task<BeaconRailroad> AddAsync(BeaconRailroad beaconRailroad)
        {
            return await _repository.AddAsync(beaconRailroad);
        }

        public async Task<IEnumerable<BeaconRailroad>> GetAllAsync(bool includeDisabled = false)
        {
            return await _repository.GetAllAsync(includeDisabled);
        }

        public async Task<BeaconRailroad?> GetByIdAsync(int beaconId, int subdivisionId)
        {
            return await _repository.GetByIdAsync(beaconId, subdivisionId);
        }

        public async Task<BeaconRailroad> UpdateAsync(BeaconRailroad beaconRailroad)
        {
            return await _repository.UpdateAsync(beaconRailroad);
        }

        public async Task<ICollection<BeaconRailroad>> UpdateAsync(ICollection<BeaconRailroad> beaconRailroads)
        {
            List<BeaconRailroad> updatedRailroads = new();

            foreach (var beaconRailroad in beaconRailroads)
            {
                BeaconRailroad updated = await UpdateAsync(beaconRailroad);

                updatedRailroads.Add(updated);
            }

            return updatedRailroads;
        }

        public async Task<bool> DeleteAsync(int beaconId, int railroadId)
        {
            return await _repository.DeleteAsync(beaconId, railroadId);
        }

        /// <summary>
        /// Enables or disables one beacon railroad, then updates every open map without waiting for the
        /// next health cycle: a disabled row is removed with BeaconRemoved, and an enabled row is sent with
        /// BeaconUpdate, which adds it back. The health cycle only sends enabled rows, so neither change is undone.
        /// </summary>
        public async Task<BeaconRailroad?> SetEnabledAsync(int beaconId, int subdivisionId, bool enabled)
        {
            var beaconRailroad = await _repository.SetEnabledAsync(beaconId, subdivisionId, enabled);
            if (beaconRailroad == null)
            {
                return null;
            }

            if (enabled)
            {
                var dto = _mapper.Map<BeaconRailroadDTO>(beaconRailroad);
                var statusByBeacon = await _serverHealthService.GetMapStatusesAsync();
                if (statusByBeacon.TryGetValue(beaconId, out var status))
                {
                    dto.ApplyServerStatus(status);
                }

                await _hubContext.Clients.All.SendAsync(NotificationMethods.BeaconUpdate, new[] { dto });
            }
            else
            {
                await _hubContext.Clients.All.SendAsync(NotificationMethods.BeaconRemoved, new { beaconID = beaconId, subdivisionID = subdivisionId });
            }

            return beaconRailroad;
        }

        public async Task TouchBeaconHealthAsync(int beaconId, DateTime timestampUtc)
        {
            await _repository.TouchBeaconHealthAsync(beaconId, timestampUtc);
        }
    }
}
