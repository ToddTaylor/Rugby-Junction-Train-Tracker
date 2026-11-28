using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Repositories;

namespace Web.Server.Services.Rules
{
    /// <summary>
    /// Rule: Discard DPU telemetry if the train was recently seen at another beacon
    /// and is now attempting to "ping-pong" back to a previous beacon within the time window.
    /// </summary>
    public class DpuAntiPingPongRule : ITelemetryRule
    {
        public const int TIME_WINDOW_MINUTES = 30;

        public const string DISCARD_REASON = "DPU Ping-Pong";

        private readonly ITelemetryRepository _telemetryRepository;

        public DpuAntiPingPongRule(ITelemetryRepository telemetryRepository)
        {
            _telemetryRepository = telemetryRepository;
        }

        public async Task<TelemetryRuleResult> ShouldDiscardAsync(TelemetryRuleContext context)
        {
            // Only applies to DPU telemetry with a TrainID
            if (context.Telemetry.Source != SourceEnum.DPU || !context.Telemetry.TrainID.HasValue)
            {
                return TelemetryRuleResult.NotDiscarded();
            }

            var minutesAgo = context.Telemetry.CreatedAt.AddMinutes(-TIME_WINDOW_MINUTES);

            // Get recent telemetry for this train within the time window, with the current one first.
            var recentTelemetry = await GetRecentTelemetryAsync(context, minutesAgo);

            recentTelemetry.RemoveAt(0); // Remove the current telemetry being evaluated.
            recentTelemetry.RemoveAll(t => t.Discarded == true);

            if (recentTelemetry.Count == 0)
            {
                // No earlier telemetry exists, so no ping-pong possible.
                return TelemetryRuleResult.NotDiscarded();
            }

            if (await BeaconIdAlreadyUsed(context.Telemetry.BeaconID, recentTelemetry[0].BeaconID, recentTelemetry))
            {
                // Discard the telemetry as it is ping-ponging back to a previous beacon.
                return TelemetryRuleResult.Discarded(DISCARD_REASON);
            }

            // No ping-pong detected.
            return TelemetryRuleResult.NotDiscarded();
        }

        /// <summary>
        /// Recent telemetry for the train, newest first, with the telemetry under evaluation at index 0.
        ///
        /// When the context names a map pin, history is that pin's own telemetry. Train IDs are reused
        /// by different trains on one railroad (this happens on CN), and mixing their readings would make
        /// a train's real move look like a return to a beacon another train passed. Without a map pin,
        /// falls back to every reading for the train ID on the railroad.
        /// </summary>
        private async Task<List<Telemetry>> GetRecentTelemetryAsync(TelemetryRuleContext context, DateTime sinceUtc)
        {
            if (context.MapPinId == null)
            {
                var byTrainId = await _telemetryRepository
                    .GetRecentsForTrainWithinTimeOffsetAsync(context.Telemetry.TrainID!.Value, context.RailroadId, sinceUtc);

                return byTrainId is { Count: > 0 } ? byTrainId : [context.Telemetry];
            }

            // The telemetry under evaluation is not stamped with its map pin until it is accepted,
            // so the query never returns it and it is placed at the front explicitly.
            var history = await _telemetryRepository.GetRecentsForMapPinAsync(context.MapPinId.Value, sinceUtc) ?? [];

            return [context.Telemetry, .. history];
        }

        private async Task<bool> BeaconIdAlreadyUsed(int newBeaconId, int lastBeaconId, List<Telemetry> recentTelemetry)
        {
            if (newBeaconId == lastBeaconId)
            {
                // Same beacon, no ping-pong.
                return false;
            }

            foreach (var entry in recentTelemetry)
            {
                if (entry.BeaconID == newBeaconId)
                {
                    // Beacon already exists in recent history.
                    return true;
                }

                if (entry.BeaconID != lastBeaconId)
                {
                    // Stop checking, a different beacon hit.
                    break;
                }
            }

            // Beacon not found in recent history.
            return false;
        }
    }
}