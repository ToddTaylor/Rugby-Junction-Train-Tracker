using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Services;

namespace Web.ServerTests.Services;

[TestClass]
public class BeaconServerStatusEvaluatorTests
{
    private static readonly DateTime Now = new(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc);

    // ── Offline ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void NeverCheckedIn_IsOffline()
    {
        var result = BeaconServerStatusEvaluator.Evaluate(new Beacon(), null, null, Now);

        Assert.AreEqual(ServerStatus.Offline, result.Status);
        CollectionAssert.AreEqual(new[] { "Never checked in" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void NoCheckInWithinThreshold_IsOffline_WithDuration()
    {
        var diagnostics = Healthy(receivedAt: Now.AddMinutes(-47));

        var result = BeaconServerStatusEvaluator.Evaluate(Expecting(), diagnostics, Now.AddMinutes(-47), Now);

        Assert.AreEqual(ServerStatus.Offline, result.Status);
        CollectionAssert.AreEqual(new[] { "No check-in for 47 min" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void OfflineThreshold_IsThreeMissedChecks_BetweenFiveAndFifteenMinutes()
    {
        Assert.AreEqual(6, BeaconServerStatusEvaluator.GetOfflineThresholdMinutes(2));
        Assert.AreEqual(5, BeaconServerStatusEvaluator.GetOfflineThresholdMinutes(1));
        Assert.AreEqual(15, BeaconServerStatusEvaluator.GetOfflineThresholdMinutes(15));
        Assert.AreEqual(15, BeaconServerStatusEvaluator.GetOfflineThresholdMinutes(null));
        Assert.AreEqual(15, BeaconServerStatusEvaluator.GetOfflineThresholdMinutes(0));
    }

    [TestMethod]
    public void TwoMinutePings_SevenMinutesQuiet_IsOffline()
    {
        var diagnostics = Healthy(receivedAt: Now.AddMinutes(-7));

        var result = BeaconServerStatusEvaluator.Evaluate(Expecting(), diagnostics, Now.AddMinutes(-7), Now);

        Assert.AreEqual(ServerStatus.Offline, result.Status);
        Assert.AreEqual(6, result.OfflineThresholdMinutes);
    }

    // ── Legacy clients ──────────────────────────────────────────────────────

    [TestMethod]
    public void CheckingInWithoutDiagnostics_IsOnline_AndDoesNotUseDiagnostics()
    {
        var result = BeaconServerStatusEvaluator.Evaluate(Expecting(), null, Now.AddMinutes(-3), Now);

        Assert.AreEqual(ServerStatus.Online, result.Status);
        Assert.AreEqual(0, result.Reasons.Count);
        Assert.IsFalse(result.UsesDiagnostics);
    }

    [TestMethod]
    public void OldReport_WhileStillCheckingIn_IsIgnored()
    {
        // The PC went back to a ConsoleApp that sends empty health checks; its last report is two hours old.
        var diagnostics = Healthy(receivedAt: Now.AddHours(-2));
        diagnostics.Programs.Single(p => p.Name == "SoftEOT").Running = 0;

        var result = BeaconServerStatusEvaluator.Evaluate(Expecting(), diagnostics, Now.AddMinutes(-3), Now);

        Assert.AreEqual(ServerStatus.Online, result.Status);
        Assert.IsFalse(result.UsesDiagnostics);
    }

    // ── Programs ────────────────────────────────────────────────────────────

    [TestMethod]
    public void AllExpectedProgramsRunning_IsOnline()
    {
        var result = Evaluate(Expecting(), Healthy());

        Assert.AreEqual(ServerStatus.Online, result.Status);
        Assert.AreEqual(0, result.Reasons.Count);
        Assert.IsTrue(result.UsesDiagnostics);
    }

    [TestMethod]
    public void FewerInstancesThanExpected_IsDegraded()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.Single(p => p.Name == "SoftEOT").Running = 1;

        var result = Evaluate(Expecting(softEot: 2), diagnostics);

        Assert.AreEqual(ServerStatus.Degraded, result.Status);
        CollectionAssert.Contains(result.Reasons.ToList(), "Only 1 of 2 SoftEOT instances running");
    }

    [TestMethod]
    public void ExpectedProgramNotRunning_IsDegraded()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.Single(p => p.Name == "Train SDR").Running = 0;

        var result = Evaluate(Expecting(), diagnostics);

        CollectionAssert.AreEqual(new[] { "Train SDR is not running" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void ExpectedProgramMissingFromReport_IsReportedNotRunning()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.RemoveAll(p => p.Name == "SoftEOT");

        var result = Evaluate(Expecting(), diagnostics);

        CollectionAssert.AreEqual(new[] { "SoftEOT is not running" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void ExpectedCountNotSet_SkipsCountCheck()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.Single(p => p.Name == "SoftEOT").Running = 0;
        var beacon = Expecting();
        beacon.ExpectedSoftEotCount = null;

        var result = Evaluate(beacon, diagnostics);

        Assert.AreEqual(ServerStatus.Online, result.Status);
    }

    [TestMethod]
    public void HungInstance_IsDegraded_EvenWithoutExpectedCount()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.Single(p => p.Name == "SoftEOT").NotResponding = 1;
        var beacon = Expecting();
        beacon.ExpectedSoftEotCount = null;

        var result = Evaluate(beacon, diagnostics);

        CollectionAssert.AreEqual(new[] { "SoftEOT is not responding" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void SeveralHungInstances_ReportsCount()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.Single(p => p.Name == "SoftEOT").NotResponding = 2;

        var result = Evaluate(Expecting(), diagnostics);

        CollectionAssert.AreEqual(new[] { "2 SoftEOT instances are not responding" }, result.Reasons.ToArray());
    }

    // ── Logs ────────────────────────────────────────────────────────────────

    [TestMethod]
    public void QuietLogs_DoNotMarkServerDegraded()
    {
        // Train SDR only writes when it decodes a train, so a healthy instance on a quiet line leaves its log alone for hours.
        var diagnostics = Healthy();
        diagnostics.Logs.Single(l => l.Prefix == "dpu_").LastWriteAt = Now.AddHours(-14);
        diagnostics.Logs.Single(l => l.Prefix == "hot").LastWriteAt = Now.AddHours(-35);

        var result = Evaluate(Expecting(), diagnostics);

        Assert.AreEqual(ServerStatus.Online, result.Status);
    }

    // ── Startup tasks, sends and disk ──────────────────────────────────────

    [TestMethod]
    public void FailedStartupTask_IsDegraded()
    {
        var diagnostics = Healthy();
        diagnostics.StartupTasks.Add(new DiagnosticsStartupTaskStatus { Name = "Start Train SDR", Found = true, LastResult = 1, LastRunAt = Now.AddHours(-6) });

        var result = Evaluate(Expecting(), diagnostics);

        CollectionAssert.AreEqual(new[] { "Startup task 'Start Train SDR' failed (0x1)" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void MissingStartupTask_IsDegraded()
    {
        var diagnostics = Healthy();
        diagnostics.StartupTasks.Add(new DiagnosticsStartupTaskStatus { Name = "Start SoftEOT", Found = false });

        var result = Evaluate(Expecting(), diagnostics);

        CollectionAssert.AreEqual(new[] { "Startup task 'Start SoftEOT' not found" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void RunningOrNeverRunStartupTask_IsNotAFailure()
    {
        var diagnostics = Healthy();
        diagnostics.StartupTasks.Add(new DiagnosticsStartupTaskStatus { Name = "Watchdog", Found = true, LastResult = 0x41301 });
        diagnostics.StartupTasks.Add(new DiagnosticsStartupTaskStatus { Name = "New task", Found = true, LastResult = 0x41303 });

        var result = Evaluate(Expecting(), diagnostics);

        Assert.AreEqual(ServerStatus.Online, result.Status);
    }

    [TestMethod]
    public void TelemetryFailuresWithoutRecentSuccess_IsDegraded()
    {
        var diagnostics = Healthy();
        diagnostics.TelemetrySendFailuresLastHour = 4;
        diagnostics.LastTelemetrySentAt = Now.AddMinutes(-40);

        var result = Evaluate(Expecting(), diagnostics);

        CollectionAssert.AreEqual(new[] { "Telemetry sends failing (4 in the last hour)" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void TelemetryFailuresWithRecentSuccess_IsOnline()
    {
        var diagnostics = Healthy();
        diagnostics.TelemetrySendFailuresLastHour = 1;
        diagnostics.LastTelemetrySentAt = Now.AddMinutes(-2);

        var result = Evaluate(Expecting(), diagnostics);

        Assert.AreEqual(ServerStatus.Online, result.Status);
    }

    [TestMethod]
    public void LowDiskSpace_IsDegraded()
    {
        var diagnostics = Healthy();
        diagnostics.LogDriveFreeBytes = 1_288_490_189; // 1.2 GB

        var result = Evaluate(Expecting(), diagnostics);

        CollectionAssert.AreEqual(new[] { "Low disk space (1.2 GB free)" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void FormatDuration_UsesMinutesHoursOrDays()
    {
        Assert.AreEqual("1 min", BeaconServerStatusEvaluator.FormatDuration(TimeSpan.FromSeconds(20)));
        Assert.AreEqual("59 min", BeaconServerStatusEvaluator.FormatDuration(TimeSpan.FromMinutes(59)));
        Assert.AreEqual("5 h", BeaconServerStatusEvaluator.FormatDuration(TimeSpan.FromHours(5.5)));
        Assert.AreEqual("9 days", BeaconServerStatusEvaluator.FormatDuration(TimeSpan.FromDays(9.2)));
    }

    // ── Train SDR ───────────────────────────────────────────────────────────

    [TestMethod]
    public void TrainSdrMissingFromOlderReport_IsNotAProblem()
    {
        // An older ConsoleApp reports SDR# instead, which is no longer checked.
        var diagnostics = Healthy();
        diagnostics.Programs.RemoveAll(p => p.Name == "Train SDR");
        diagnostics.Programs.Add(new DiagnosticsProgramStatus { Name = "SDR#", Running = 0 });

        var result = Evaluate(Expecting(), diagnostics);

        Assert.AreEqual(ServerStatus.Online, result.Status);
    }

    [TestMethod]
    public void TrainSdrNotResponding_IsDegraded()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.Single(p => p.Name == "Train SDR").NotResponding = 1;

        CollectionAssert.AreEqual(new[] { "Train SDR is not responding" }, Evaluate(Expecting(), diagnostics).Reasons.ToArray());
    }

    [TestMethod]
    public void ExpectedPrograms_AreTrainSdrAndSoftEot()
    {
        CollectionAssert.AreEqual(
            new[] { "Train SDR", "SoftEOT" },
            BeaconServerStatusEvaluator.GetExpectedPrograms(Expecting()).Select(p => p.Name).ToArray());
    }

    [TestMethod]
    public void RetiredProgramInReport_IsIgnored()
    {
        // A ConsoleApp that has not updated yet still reports SoftDPU.
        var diagnostics = Healthy();
        diagnostics.Programs.Add(new DiagnosticsProgramStatus { Name = "SoftDPU", Running = 0, NotResponding = 1 });

        Assert.AreEqual(ServerStatus.Online, Evaluate(Expecting(), diagnostics).Status);
    }

    // ── Cleared problems ────────────────────────────────────────────────────

    [TestMethod]
    public void ClearedProblem_DoesNotCount_AndIsListedAsCleared()
    {
        var diagnostics = Healthy();
        diagnostics.StartupTasks.Add(new DiagnosticsStartupTaskStatus { Name = @"\TrainTracker\Daily Restart", Found = true, LastResult = 1, LastRunAt = Now.AddHours(-6) });
        var cleared = new[] { Cleared(@"Startup task '\TrainTracker\Daily Restart' failed (0x1)", Now.AddHours(-1)) };

        var result = Evaluate(Expecting(), diagnostics, cleared);

        Assert.AreEqual(ServerStatus.Online, result.Status);
        Assert.AreEqual(0, result.Reasons.Count);
        CollectionAssert.AreEqual(new[] { @"Startup task '\TrainTracker\Daily Restart' failed (0x1)" }, result.ClearedReasons.ToArray());
    }

    [TestMethod]
    public void ClearedStartupTaskFailure_ComesBackWhenTheTaskRunsAgainAndFails()
    {
        var diagnostics = Healthy();
        diagnostics.StartupTasks.Add(new DiagnosticsStartupTaskStatus { Name = "Daily Restart", Found = true, LastResult = 2, LastRunAt = Now.AddMinutes(-10) });
        var cleared = new[] { Cleared("Startup task 'Daily Restart' failed (0x1)", Now.AddHours(-20)) };

        var result = Evaluate(Expecting(), diagnostics, cleared);

        Assert.AreEqual(ServerStatus.Degraded, result.Status);
        CollectionAssert.AreEqual(new[] { "Startup task 'Daily Restart' failed (0x2)" }, result.Reasons.ToArray());
        Assert.AreEqual(0, result.ClearedReasons.Count);
    }

    [TestMethod]
    public void ClearedProblem_StillClearedWhenOnlyItsDetailsChange()
    {
        var diagnostics = Healthy();
        diagnostics.TelemetrySendFailuresLastHour = 9;
        diagnostics.LastTelemetrySentAt = Now.AddHours(-2);
        var cleared = new[] { Cleared("Telemetry sends failing (4 in the last hour)", Now.AddMinutes(-30)) };

        var result = Evaluate(Expecting(), diagnostics, cleared);

        Assert.AreEqual(ServerStatus.Online, result.Status);
        CollectionAssert.AreEqual(new[] { "Telemetry sends failing (9 in the last hour)" }, result.ClearedReasons.ToArray());
    }

    [TestMethod]
    public void ClearingOneProblem_LeavesOthersCounting()
    {
        var diagnostics = Healthy();
        diagnostics.Programs.Single(p => p.Name == "SoftEOT").Running = 0;
        diagnostics.LogDriveFreeBytes = 1_000_000_000;
        var cleared = new[] { Cleared("Low disk space (0.9 GB free)", Now.AddMinutes(-5)) };

        var result = Evaluate(Expecting(), diagnostics, cleared);

        Assert.AreEqual(ServerStatus.Degraded, result.Status);
        CollectionAssert.AreEqual(new[] { "SoftEOT is not running" }, result.Reasons.ToArray());
    }

    [TestMethod]
    public void ClearedProblems_DoNotHideOffline()
    {
        var cleared = new[] { Cleared("No check-in for 47 min", Now.AddMinutes(-1)) };

        var result = BeaconServerStatusEvaluator.Evaluate(Expecting(), Healthy(Now.AddMinutes(-47)), Now.AddMinutes(-47), Now, cleared);

        Assert.AreEqual(ServerStatus.Offline, result.Status);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private static BeaconServerStatusEvaluator.Result Evaluate(
        Beacon beacon, BeaconDiagnostics diagnostics, IReadOnlyCollection<ClearedServerAlert>? cleared = null) =>
        BeaconServerStatusEvaluator.Evaluate(beacon, diagnostics, diagnostics.LastUpdate, Now, cleared);

    private static ClearedServerAlert Cleared(string reason, DateTime clearedAt) =>
        new() { Reason = reason, ClearedAt = clearedAt, ClearedBy = "Todd Taylor" };

    private static Beacon Expecting(int trainSdr = 1, int softEot = 1) => new()
    {
        ID = 1,
        Name = "Rugby Junction",
        ExpectedTrainSdrCount = trainSdr,
        ExpectedSoftEotCount = softEot,
    };

    private static BeaconDiagnostics Healthy(DateTime? receivedAt = null) => new()
    {
        BeaconID = 1,
        LastUpdate = receivedAt ?? Now.AddMinutes(-1),
        CollectedAt = receivedAt ?? Now.AddMinutes(-1),
        HealthPingIntervalMinutes = 2,
        LogDriveFreeBytes = 41_000_000_000,
        LastTelemetrySentAt = Now.AddMinutes(-12),
        Programs =
        [
            new DiagnosticsProgramStatus { Name = "Train SDR", Running = 1 },
            new DiagnosticsProgramStatus { Name = "SoftEOT", Running = 1 },
        ],
        Logs =
        [
            new DiagnosticsLogFileStatus { Prefix = "eot", LastWriteAt = Now.AddMinutes(-12) },
            new DiagnosticsLogFileStatus { Prefix = "hot", LastWriteAt = Now.AddMinutes(-30) },
            new DiagnosticsLogFileStatus { Prefix = "dpu_", LastWriteAt = Now.AddMinutes(-3) },
        ],
    };
}
