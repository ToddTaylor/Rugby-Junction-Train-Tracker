using Web.Server.DTOs;
using Web.Server.Entities;

namespace Web.Server.Services
{
    /// <summary>The map pin that moved together with another, and when both were heard.</summary>
    public record MapPinMovementMatch(MapPin MapPin, IReadOnlyList<MapPinMergeEvidenceDTO> Evidence);

    public interface IMapPinMergeService
    {
        /// <summary>
        /// Finds the one map pin that belongs to the same train as <paramref name="mapPin"/>, which
        /// <paramref name="telemetry"/> has just updated. Null when there is none, when more than one pin
        /// could be it, or when an Admin has turned this off.
        /// </summary>
        Task<MapPinMovementMatch?> FindMovementMatchAsync(MapPin mapPin, Telemetry telemetry);

        Task RecordAsync(MapPinMerge merge);

        Task<MapPinMergePageDTO> GetPageAsync(int page, int pageSize);

        Task<MapPinMergeSettingsDTO> GetSettingsAsync();

        Task<MapPinMergeSettingsDTO> UpdateSettingsAsync(bool movementMergeEnabled);
    }
}
