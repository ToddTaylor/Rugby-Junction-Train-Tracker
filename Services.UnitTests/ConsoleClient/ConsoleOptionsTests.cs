using FluentAssertions;
using Services.ConsoleClient;

namespace Services.UnitTests.ConsoleClient;

[TestClass]
public class ConsoleOptionsTests
{
    [TestMethod]
    public void Parse_NoArguments_RunsAndUpdates()
    {
        var options = ConsoleOptions.Parse([]);

        options.Mode.Should().Be(ConsoleMode.Run);
        options.NoUpdate.Should().BeFalse();
    }

    [TestMethod]
    public void Parse_ConfigureWithEverySetting_ReadsThem()
    {
        var options = ConsoleOptions.Parse([
            "--configure",
            "--settings-dir", @"C:\Users\Rugby Junction\AppData\Local\RugbyJunctionTrainTracker",
            "--log-dir", @"C:\TrainTracker\Logs",
            "--beacon-id", "RugbyJunctionAPI=12",
            "--beacon-id", "RugbyJunctionAPIBeta=3",
            "--device-key", "RugbyJunctionAPI=abc",
            "--device-key", "RugbyJunctionAPIBeta",
            "--allow-remote-commands", "true",
            "--restart-apps-command", @"""C:\TrainTracker\AutoIt\RestartApps.exe""",
        ]);

        options.Mode.Should().Be(ConsoleMode.Configure);
        options.SettingsDirectory.Should().Be(@"C:\Users\Rugby Junction\AppData\Local\RugbyJunctionTrainTracker");
        options.LogDirectory.Should().Be(@"C:\TrainTracker\Logs");
        options.BeaconIds.Should().Equal(new Dictionary<string, string> { ["RugbyJunctionAPI"] = "12", ["RugbyJunctionAPIBeta"] = "3" });
        options.DeviceKeys["RugbyJunctionAPI"].Should().Be("abc");
        options.DeviceKeys["RugbyJunctionAPIBeta"].Should().BeNull("a key without a value is read from standard input");
        options.AllowRemoteCommands.Should().BeTrue();
        options.RestartAppsCommand.Should().Be(@"C:\TrainTracker\AutoIt\RestartApps.exe");
    }

    [TestMethod]
    public void Parse_DashValues_ClearTheSetting()
    {
        var options = ConsoleOptions.Parse(["--configure", "--device-key", "RugbyJunctionAPI=-", "--restart-apps-command", "-"]);

        options.DeviceKeys["RugbyJunctionAPI"].Should().BeEmpty();
        options.RestartAppsCommand.Should().BeEmpty();
    }

    [TestMethod]
    public void Parse_SettingWithoutConfigure_Throws()
    {
        var parse = () => ConsoleOptions.Parse(["--log-dir", @"C:\TrainTracker\Logs"]);

        parse.Should().Throw<ArgumentException>().WithMessage("*--configure*");
    }

    [TestMethod]
    [DataRow("--unknown")]
    [DataRow("--configure", "--log-dir")]
    [DataRow("--configure", "--beacon-id", "RugbyJunctionAPI")]
    [DataRow("--configure", "--beacon-id", "=12")]
    [DataRow("--configure", "--allow-remote-commands", "maybe")]
    [DataRow("--configure", "--version")]
    public void Parse_InvalidCommandLine_Throws(params string[] args)
    {
        var parse = () => ConsoleOptions.Parse(args);

        parse.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void Parse_Version_PrintsVersion()
    {
        ConsoleOptions.Parse(["--version"]).Mode.Should().Be(ConsoleMode.Version);
    }
}
