using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public interface IPassengerMapPinRepository
    {
        Task<IEnumerable<PassengerMapPin>> GetAllAsync();
        Task<PassengerMapPin?> GetByTrainIdAsync(string trainId);
        Task<PassengerMapPin?> GetByTrainNumberAsync(string trainNum);
        Task<PassengerMapPin> UpsertAsync(PassengerMapPin passengerMapPin);
        Task<bool> MarkStaleByTrainNumberAsync(string trainNum);
        Task<bool> DeleteByTrainIdAsync(string trainId);
        Task<bool> DeleteByTrainNumberAsync(string trainNum);

        /// <summary>Deletes the pins of a train number whose train ID is not in <paramref name="keepTrainIds"/>, and returns their train IDs.</summary>
        Task<IReadOnlyList<string>> DeleteByTrainNumberExceptAsync(string trainNum, IReadOnlyCollection<string> keepTrainIds);

        /// <summary>Deletes the pins of a train number last reported at or before the given UTC time, and returns their train IDs.</summary>
        Task<IReadOnlyList<string>> DeleteStaleByTrainNumberAsync(string trainNum, DateTime reportedAtOrBeforeUtc);
    }
}