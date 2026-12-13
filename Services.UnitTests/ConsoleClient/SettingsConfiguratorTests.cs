using FluentAssertions;
using Services.ConsoleClient;
using Services.Models;

namespace Services.UnitTests.ConsoleClient;

[TestClass]
public class SettingsConfiguratorTests
{
    private static AppSettings NewSettings() => new()
    {
        LogDirectoryPath = @"C:\Old\Logs",
        Subscribers =
        [
            new Subscriber { ID = "RugbyJunctionAPI", Beacon = new Beacon { BeaconID = "-1", DeviceKey = "old" } },
            new Subscriber { ID = "RugbyJunctionAPIBeta", Beacon = new Beacon { BeaconID = "-1" } },
        ],
        RestartAppsCommand = @"C:\Old\RestartApps.exe",
    };

    private static IReadOnlyList<string> Apply(AppSettings settings, string[] args, string input = "", bool exists = true) =>
        SettingsConfigurator.Apply(settings, ConsoleOptions.Parse(args), new StringReader(input), _ => exists, _ => exists);

    [TestMethod]
    public void Apply_EverySetting_ChangesThem()
    {
        var settings = NewSettings();

        var problems = Apply(settings, [
            "--configure", "--log-dir", @"C:\TrainTracker\Logs",
            "--beacon-id", "rugbyjunctionapi=12", "--beacon-id", "RugbyJunctionAPIBeta=3",
            "--device-key", "RugbyJunctionAPI", "--device-key", "RugbyJunctionAPIBeta=beta-key",
            "--allow-remote-commands", "true", "--restart-apps-command", @"C:\TrainTracker\AutoIt\RestartApps.exe",
        ], input: "production-key\n");

        problems.Should().BeEmpty();
        settings.LogDirectoryPath.Should().Be(@"C:\TrainTracker\Logs");
        settings.Subscribers[0].Beacon.BeaconID.Should().Be("12");
        settings.Subscribers[0].Beacon.DeviceKey.Should().Be("production-key");
        settings.Subscribers[1].Beacon.BeaconID.Should().Be("3");
        settings.Subscribers[1].Beacon.DeviceKey.Should().Be("beta-key");
        settings.AllowRemoteCommands.Should().BeTrue();
        settings.RestartAppsCommand.Should().Be(@"C:\TrainTracker\AutoIt\RestartApps.exe");
    }

    [TestMethod]
    public void Apply_SettingsNotGiven_KeepTheirValues()
    {
        var settings = NewSettings();

        Apply(settings, ["--configure", "--beacon-id", "RugbyJunctionAPI=12"]).Should().BeEmpty();

        settings.LogDirectoryPath.Should().Be(@"C:\Old\Logs");
        settings.Subscribers[0].Beacon.DeviceKey.Should().Be("old");
        settings.RestartAppsCommand.Should().Be(@"C:\Old\RestartApps.exe");
    }

    [TestMethod]
    public void Apply_Dash_ClearsDeviceKeyAndRestartCommand()
    {
        var settings = NewSettings();

        Apply(settings, ["--configure", "--device-key", "RugbyJunctionAPI", "--restart-apps-command", "-"], input: "-\n")
            .Should().BeEmpty();

        settings.Subscribers[0].Beacon.DeviceKey.Should().BeNull();
        settings.RestartAppsCommand.Should().BeNull();
    }

    [TestMethod]
    public void Apply_Problems_ChangeNothing()
    {
        var settings = NewSettings();

        var problems = Apply(settings, [
            "--configure", "--log-dir", @"C:\Missing", "--beacon-id", "RugbyJunctionAPI=12", "--beacon-id", "Other=4",
            "--device-key", "RugbyJunctionAPIBeta", "--restart-apps-command", @"C:\Missing.exe",
        ], exists: false);

        problems.Should().HaveCount(4);
        problems.Should().Contain(p => p.Contains("Other") && p.Contains("RugbyJunctionAPI, RugbyJunctionAPIBeta"));
        problems.Should().Contain(p => p.Contains("standard input"));
        settings.LogDirectoryPath.Should().Be(@"C:\Old\Logs");
        settings.Subscribers[0].Beacon.BeaconID.Should().Be("-1");
    }
}
