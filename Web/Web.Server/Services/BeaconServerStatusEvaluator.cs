using System.Globalization;
using Web.Server.Entities;
using Web.Server.Enums;

namespace Web.Server.Services
{
    /// <summary>
    /// Decides whether a beacon PC is Online, Degraded or Offline from its last check-in and its latest
    /// diagnostics report, and lists the problems in plain language. Log file ages are reported but never
    /// mark a PC Degraded: SoftEOT and SoftDPU only write when they decode a train, so a quiet line leaves
    /// a healthy program's log untouched for hours. Problems a support user cleared are left out of the status
    /// while they last; a cleared startup task failure comes back when the task runs again and fails.
    /// </summary>
    public static class BeaconServerStatusEvaluator
    {
        /// <summary>
        /// Rugby Junction Train SDR. A scheduled task starts it again within a minute after it stops, so a report
        /// that it is not running normally clears by itself at the next check-in.
        /// </summary>
        public const string TrainSdr = "Train SDR";
        public const string SoftEot = "SoftEOT";
        public const string SoftDpu = "SoftDPU";

        /// <summary>
        /// Telemetry sends are reported as failing when failures were seen and nothing succeeded for this long.
        /// </summary>
        public const int TelemetryFailureMinutes = 15;

        public const long LowDiskSpaceBytes = 2L * 1024 * 1024 * 1024;

        // Task Scheduler "Last Result" codes that are not failures: the task is still running, or has not run yet.
        private const int TaskStillRunning = 0x41301;
        private const int TaskHasNotRun = 0x41303;

        /// <param name="Reasons">Problems behind the status, without the cleared ones.</param>
        /// <param name="ClearedReasons">Problems still present that a support user cleared, so they do not count.</param>
        public sealed record Result(
            ServerStatus Status,
            IReadOnlyList<string> Reasons,
            int OfflineThresholdMinutes,
            bool UsesDiagnostics,
            IReadOnlyList<string> ClearedReasons)
        {
            public Result(ServerStatus status, IReadOnlyList<string> reasons, int offlineThresholdMinutes, bool usesDiagnostics)
                : this(status, reasons, offlineThresholdMinutes, usesDiagnostics, [])
            {
            }
        }

        /// <summary>
        /// The longest a PC may go without a check-in before it is Offline.
        /// </summary>
        public const int MaxOfflineThresholdMinutes = 15;

        /// <summary>
        /// Minutes without a check-in before a PC is Offline: three missed health checks, at least 5 minutes,
        /// and never longer than MaxOfflineThresholdMinutes.
        /// </summary>
        public static int GetOfflineThresholdMinutes(int? healthPingIntervalMinutes)
        {
            if (healthPingIntervalMinutes is not > 0)
            {
                return MaxOfflineThresholdMinutes;
            }

            return Math.Min(MaxOfflineThresholdMinutes, Math.Max(3 * healthPingIntervalMinutes.Value, 5));
        }

        /// <summary>
        /// Programs the dashboard tracks, with the number of instances the beacon should run (null = not checked).
        /// </summary>
        public static IReadOnlyList<(string Name, int? Expected)> GetExpectedPrograms(Beacon beacon) =>
        [
            (TrainSdr, beacon.ExpectedTrainSdrCount),
            (SoftEot, beacon.ExpectedSoftEotCount),
            (SoftDpu, beacon.ExpectedSoftDpuCount),
        ];

        public static Result Evaluate(
            Beacon beacon,
            BeaconDiagnostics? diagnostics,
            DateTime? lastCheckIn,
            DateTime utcNow,
            IReadOnlyCollection<ClearedServerAlert>? clearedAlerts = null)
        {
            var threshold = GetOfflineThresholdMinutes(diagnostics?.HealthPingIntervalMinutes);

            if (lastCheckIn == null)
            {
                return new Result(ServerStatus.Offline, ["Never checked in"], threshold, false);
            }

            var sinceCheckIn = utcNow - lastCheckIn.Value;
            if (sinceCheckIn > TimeSpan.FromMinutes(threshold))
            {
                return new Result(ServerStatus.Offline, [$"No check-in for {FormatDuration(sinceCheckIn)}"], threshold, false);
            }

            // A report older than the threshold means the PC is still checking in without diagnostics (an older ConsoleApp).
            if (diagnostics == null || utcNow - diagnostics.LastUpdate > TimeSpan.FromMinutes(threshold))
            {
                return new Result(ServerStatus.Online, [], threshold, false);
            }

            // Each problem with the time after which a clear no longer covers it (null: a clear lasts while the problem does).
            var problems = new List<(string Reason, DateTime? ClearExpiresAfter)>();
            AddProgramReasons(beacon, diagnostics, problems);
            AddStartupTaskReasons(diagnostics, problems);
            AddTelemetrySendReasons(diagnostics, utcNow, problems);

            if (diagnostics.LogDriveFreeBytes is { } freeBytes && freeBytes < LowDiskSpaceBytes)
            {
                problems.Add(($"Low disk space ({(freeBytes / (1024d * 1024 * 1024)).ToString("0.0", CultureInfo.InvariantCulture)} GB free)", null));
            }

            var reasons = new List<string>();
            var cleared = new List<string>();
            foreach (var (reason, clearExpiresAfter) in problems)
            {
                var isCleared = clearedAlerts?.Any(c => c.Matches(reason) && (clearExpiresAfter == null || clearExpiresAfter <= c.ClearedAt)) == true;
                (isCleared ? cleared : reasons).Add(reason);
            }

            return new Result(reasons.Count > 0 ? ServerStatus.Degraded : ServerStatus.Online, reasons, threshold, true, cleared);
        }

        private static void AddProgramReasons(Beacon beacon, BeaconDiagnostics diagnostics, List<(string, DateTime?)> problems)
        {
            foreach (var (name, expected) in GetExpectedPrograms(beacon))
            {
                var reported = FindProgram(diagnostics, name);

                // ConsoleApp versions before Train SDR monitoring do not report it; that says nothing about whether it runs.
                if (reported == null && IsReportedOnlyByNewerClients(name))
                {
                    continue;
                }

                var running = reported?.Running ?? 0;
                if (expected is > 0 && running == 0)
                {
                    problems.Add(($"{name} is not running", null));
                }
                else if (expected.HasValue && running < expected.Value)
                {
                    problems.Add(($"Only {running} of {expected.Value} {name} instances running", null));
                }

                if (reported is { NotResponding: > 0 })
                {
                    problems.Add((reported.NotResponding == 1
                        ? $"{name} is not responding"
                        : $"{reported.NotResponding} {name} instances are not responding", null));
                }
            }
        }

        /// <summary>
        /// True for a program that older ConsoleApp versions leave out of their reports, so its absence means unknown.
        /// </summary>
        public static bool IsReportedOnlyByNewerClients(string programName) => programName == TrainSdr;

        private static void AddStartupTaskReasons(BeaconDiagnostics diagnostics, List<(string, DateTime?)> problems)
        {
            foreach (var task in diagnostics.StartupTasks)
            {
                if (!task.Found)
                {
                    problems.Add(($"Startup task '{task.Name}' not found", null));
                }
                else if (task.LastResult is { } result && result != 0 && result != TaskStillRunning && result != TaskHasNotRun)
                {
                    // Clearing a failure covers that run only: the next run that fails is a new problem.
                    problems.Add(($"Startup task '{task.Name}' failed (0x{result:X})", task.LastRunAt));
                }
            }
        }

        private static void AddTelemetrySendReasons(BeaconDiagnostics diagnostics, DateTime utcNow, List<(string, DateTime?)> problems)
        {
            if (diagnostics.TelemetrySendFailuresLastHour == 0)
            {
                return;
            }

            var recentSuccess = diagnostics.LastTelemetrySentAt is { } lastSent &&
                utcNow - lastSent <= TimeSpan.FromMinutes(TelemetryFailureMinutes);

            if (!recentSuccess)
            {
                problems.Add(($"Telemetry sends failing ({diagnostics.TelemetrySendFailuresLastHour} in the last hour)", null));
            }
        }

        private static DiagnosticsProgramStatus? FindProgram(BeaconDiagnostics diagnostics, string name) =>
            diagnostics.Programs.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        public static string FormatDuration(TimeSpan duration)
        {
            if (duration < TimeSpan.FromHours(1))
            {
                return $"{Math.Max(1, (int)duration.TotalMinutes)} min";
            }

            if (duration < TimeSpan.FromHours(48))
            {
                return $"{(int)duration.TotalHours} h";
            }

            return $"{(int)duration.TotalDays} days";
        }
    }
}
