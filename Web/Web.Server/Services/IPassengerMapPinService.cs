using Web.Server.DTOs;
using Web.Server.Entities;

namespace Web.Server.Services
{
    public interface IPassengerMapPinService
    {
        Task<IEnumerable<PassengerMapPinDTO>> GetPassengerMapPinsAsync();
        /// <summary>
        /// Saves the pin and sends it to the map. Returns null, and does neither, when the pin already
        /// holds this exact report.
        /// </summary>
        Task<PassengerMapPinDTO?> UpsertAsync(PassengerMapPin passengerMapPin);
        Task DeleteByTrainIdAsync(string trainId);
        Task DeleteByTrainNumberAsync(string trainNum);

        /// <summary>
        /// Removes the pins of a train number that the provider no longer lists, such as yesterday's run of a
        /// daily train, which would otherwise stay on the map at its last position.
        /// </summary>
        Task DeleteMissingRunsAsync(string trainNum, IReadOnlyCollection<string> currentTrainIds);

        /// <summary>
        /// Removes the pins of a train number whose last report was made at or before the given UTC time.
        /// </summary>
        Task DeleteStaleAsync(string trainNum, DateTime reportedAtOrBeforeUtc);
    }
}