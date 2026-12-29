using Microsoft.AspNetCore.SignalR;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Hubs;
using Web.Server.Repositories;

namespace Web.Server.Services
{
    public class PassengerMapPinService : IPassengerMapPinService
    {
        private const string AmtrakProvider = "Amtrak";

        private readonly IPassengerMapPinRepository _repository;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IPassengerRouteShapeStore _routeShapeStore;

        public PassengerMapPinService(
            IPassengerMapPinRepository repository,
            IHubContext<NotificationHub> hubContext,
            IPassengerRouteShapeStore routeShapeStore)
        {
            _repository = repository;
            _hubContext = hubContext;
            _routeShapeStore = routeShapeStore;
        }

        public async Task<IEnumerable<PassengerMapPinDTO>> GetPassengerMapPinsAsync()
        {
            var entities = await _repository.GetAllAsync();
            return entities.Select(MapPassengerPin).ToList();
        }

        public async Task<PassengerMapPinDTO?> UpsertAsync(PassengerMapPin passengerMapPin)
        {
            // The feed is polled more often than trains report, so most polls return the report the map
            // already has. Those are not written or sent again.
            var existing = await _repository.GetByTrainIdAsync(passengerMapPin.TrainId);
            if (existing != null && IsSameReport(existing, passengerMapPin))
            {
                return null;
            }

            var entity = await _repository.UpsertAsync(passengerMapPin);
            var dto = MapPassengerPin(entity);
            await _hubContext.Clients.All.SendAsync(NotificationMethods.PassengerPinUpdate, dto);
            return dto;
        }

        public async Task DeleteByTrainIdAsync(string trainId)
        {
            if (await _repository.DeleteByTrainIdAsync(trainId))
            {
                await _hubContext.Clients.All.SendAsync(NotificationMethods.PassengerPinRemoved, new { trainId });
            }
        }

        public async Task DeleteByTrainNumberAsync(string trainNum)
        {
            if (await _repository.DeleteByTrainNumberAsync(trainNum))
            {
                await _hubContext.Clients.All.SendAsync(NotificationMethods.PassengerPinRemoved, new { trainNum });
            }
        }

        public async Task DeleteMissingRunsAsync(string trainNum, IReadOnlyCollection<string> currentTrainIds)
        {
            foreach (var trainId in await _repository.DeleteByTrainNumberExceptAsync(trainNum, currentTrainIds))
            {
                await _hubContext.Clients.All.SendAsync(NotificationMethods.PassengerPinRemoved, new { trainId });
            }
        }

        public async Task DeleteStaleAsync(string trainNum, DateTime reportedAtOrBeforeUtc)
        {
            foreach (var trainId in await _repository.DeleteStaleByTrainNumberAsync(trainNum, reportedAtOrBeforeUtc))
            {
                await _hubContext.Clients.All.SendAsync(NotificationMethods.PassengerPinRemoved, new { trainId });
            }
        }

        private static bool IsSameReport(PassengerMapPin existing, PassengerMapPin incoming)
        {
            return existing.UpdatedAt == incoming.UpdatedAt
                && existing.Latitude.Equals(incoming.Latitude)
                && existing.Longitude.Equals(incoming.Longitude)
                && existing.Velocity == incoming.Velocity
                && existing.IsStale == incoming.IsStale
                && string.Equals(existing.Heading, incoming.Heading, StringComparison.Ordinal)
                && string.Equals(existing.NextStationCode, incoming.NextStationCode, StringComparison.Ordinal)
                && string.Equals(existing.RouteName, incoming.RouteName, StringComparison.Ordinal)
                && string.Equals(existing.TrainNum, incoming.TrainNum, StringComparison.Ordinal)
                && string.Equals(existing.Provider, incoming.Provider, StringComparison.Ordinal);
        }

        private PassengerMapPinDTO MapPassengerPin(PassengerMapPin entity)
        {
            return new PassengerMapPinDTO
            {
                ID = entity.ID,
                Provider = entity.Provider,
                RouteName = entity.RouteName,
                TrainNum = entity.TrainNum,
                TrainId = entity.TrainId,
                Heading = entity.Heading,
                Latitude = entity.Latitude,
                Longitude = entity.Longitude,
                Velocity = entity.Velocity,
                UpdatedAt = entity.UpdatedAt,
                PathAhead = GetPathAhead(entity),
                IsStale = entity.IsStale,
                CreatedAt = entity.CreatedAt,
                LastUpdate = entity.LastUpdate
            };
        }

        private IReadOnlyList<double[]> GetPathAhead(PassengerMapPin entity)
        {
            // The track lines come from Amtrak's schedule, so other providers' trains are not matched to them.
            if (!string.Equals(entity.Provider, AmtrakProvider, StringComparison.OrdinalIgnoreCase))
            {
                return [];
            }

            return PassengerRoutePathCalculator.GetPathAhead(
                _routeShapeStore.Current,
                new PassengerRoutePathCalculator.PathRequest(
                    entity.TrainNum,
                    entity.RouteName,
                    entity.Heading,
                    entity.Latitude,
                    entity.Longitude,
                    entity.NextStationCode));
        }
    }
}
