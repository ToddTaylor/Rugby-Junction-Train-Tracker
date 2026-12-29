using FluentAssertions;
using Services.Models;
using System.Text.Json;

namespace Services.UnitTests.Models;

[TestClass]
public class AppSettingsTests
{
    [TestMethod]
    public void UpdateMonitoredProcesses_SettingsSavedWithRetiredPrograms_RemovesThemAddsTrainSdrAndKeepsOtherEntries()
    {
        // Settings saved by a ConsoleApp that monitored AirSpy SDR# and SoftDPU, with SoftEOT changed by hand.
        const string savedJson = """
            {
              "LogDirectoryPath": "C:\\TrainTracker\\Logs",
              "MonitoredProcesses": [
                { "Name": "SDR#", "ProcessName": "SDRSharp*" },
                { "Name": "SoftEOT", "ProcessName": "SoftEOT_Custom" },
                { "Name": "SoftDPU", "ProcessName": "SoftDPU" },
                { "Name": "SDR# slices", "ProcessName": "SDRSharp*", "WindowTitleContains": "Sharp Slicer" }
              ]
            }
            """;
        var settings = JsonSerializer.Deserialize<AppSettings>(savedJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        settings.UpdateMonitoredProcesses();

        settings.MonitoredProcesses.Select(p => p.Name).Should().Equal("SoftEOT", "Train SDR");
        settings.MonitoredProcesses.Single(p => p.Name == "SoftEOT").ProcessName.Should().Be("SoftEOT_Custom");
        settings.MonitoredProcesses.Single(p => p.Name == "Train SDR").ProcessName.Should().Be("RugbyJunctionTrainSDR");
    }

    [TestMethod]
    public void UpdateMonitoredProcesses_DefaultsOrNull_LeavesOneOfEach()
    {
        var settings = new AppSettings();
        settings.UpdateMonitoredProcesses();
        settings.MonitoredProcesses.Should().HaveCount(AppSettings.DefaultMonitoredProcesses().Count);

        settings.MonitoredProcesses = null!;
        settings.UpdateMonitoredProcesses();
        settings.MonitoredProcesses.Should().HaveCount(AppSettings.DefaultMonitoredProcesses().Count);
    }

    [TestMethod]
    public void DefaultMonitoredProcesses_DoNotIncludeRetiredPrograms()
    {
        AppSettings.DefaultMonitoredProcesses().Should().NotContain(p =>
            p.ProcessName.StartsWith("SDRSharp") || AppSettings.RetiredMonitoredProcessNames.Contains(p.Name));
    }
}
