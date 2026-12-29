using Web.Server.DTOs;
using Web.Server.Entities;

namespace Web.Server.Services
{
    public interface ITelemetryService
    {
        Task<Telemetry> CreateMapPinAsync(Telemetry telemetry);
        Task<(List<Telemetry> Items, int TotalCount)> GetTelemetryPageAsync(TelemetryLogQuery query);
        Task<List<string>> GetTelemetryBeaconNamesAsync();
        Task<Telemetry?> GetTelemetryByIdAsync(int id);
    }
}