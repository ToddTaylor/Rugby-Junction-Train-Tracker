using Web.Server.DTOs;
using Web.Server.Entities;

namespace Web.Server.Services
{
    public interface IServerHealthService
    {
        /// <summary>
        /// Stores the diagnostics report a beacon PC sent with its health check.
        /// </summary>
        Task RecordDiagnosticsAsync(int beaconId, BeaconDiagnostics diagnostics);

        /// <summary>
        /// Server Health rows the user may see: every beacon for Admins, and beacons on their own
        /// subdivisions for Custodians. Other users get an empty list. A beacon whose beacon railroads are all
        /// disabled is left out.
        /// </summary>
        Task<IReadOnlyList<ServerHealthDTO>> GetServerHealthAsync(User user);

        /// <summary>
        /// The confirmed Server Health status of every beacon, keyed by beacon ID, for showing on the map.
        /// </summary>
        Task<IReadOnlyDictionary<int, BeaconMapStatus>> GetMapStatusesAsync();

        /// <summary>
        /// True for Admins, and for Custodians of a subdivision the beacon serves.
        /// </summary>
        Task<bool> CanManageBeaconAsync(User user, int beaconId);

        /// <summary>
        /// Returns false when the beacon does not exist.
        /// </summary>
        Task<bool> UpdateExpectedProgramsAsync(int beaconId, UpdateServerExpectationsDTO expectations);

        /// <summary>
        /// Stops status-change pop-ups for the beacon until the mute ends. Returns false when the beacon does not exist.
        /// </summary>
        Task<bool> MuteAlertsAsync(int beaconId, MuteServerAlertsDTO mute, User mutedBy);

        /// <summary>
        /// Returns false when the beacon does not exist.
        /// </summary>
        Task<bool> UnmuteAlertsAsync(int beaconId);

        /// <summary>
        /// Clears a problem the beacon PC reports now, so it no longer counts toward the server's status. The clear
        /// ends when the PC stops reporting the problem; a cleared startup task failure also comes back when the task
        /// runs again and fails. When nothing else is wrong, the server becomes Online at once without a pop-up.
        /// </summary>
        Task<ClearAlertResult> ClearAlertAsync(int beaconId, string reason, User clearedBy);

        /// <summary>
        /// Counts a cleared problem toward the server's status again. Returns false when it is not cleared.
        /// </summary>
        Task<bool> RestoreAlertAsync(int beaconId, string reason);

        /// <summary>
        /// Evaluates every beacon, saves its alert state, and returns the status changes support users should be told
        /// about, each with the users who may see that beacon. A beacon whose beacon railroads are all disabled is
        /// skipped. Called once a minute by ServerHealthMonitorService.
        /// </summary>
        Task<IReadOnlyList<ServerStatusChange>> DetectStatusChangesAsync();
    }

    public enum ClearAlertResult
    {
        Cleared,
        NotFound,

        /// <summary>
        /// The PC is not reporting that problem now, or the server is offline.
        /// </summary>
        NotActive,
    }

    /// <summary>
    /// A status change to announce, and the IDs of the Admins and Custodians who should receive it.
    /// </summary>
    public record ServerStatusChange(ServerStatusChangedDTO Notification, IReadOnlyList<int> RecipientUserIds);
}
