using FluentAssertions;
using Services.ConsoleClient;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Services.UnitTests.ConsoleClient;

[TestClass]
public class ReleaseManifestTests
{
    private const string Hash = "0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef";

    [TestMethod]
    public void Parse_TrainSdrFormat_ReadsVersionAndLowerCaseHash()
    {
        var manifest = ReleaseManifest.Parse($"version = 1.2.3\r\nsha256 = {Hash}\r\n");

        manifest.Should().NotBeNull();
        manifest!.Version.Should().Be(new Version(1, 2, 3));
        manifest.Sha256.Should().Be(Hash.ToLowerInvariant());
        ReleaseManifest.Parse(manifest.ToString()).Should().Be(manifest);
    }

    [TestMethod]
    [DataRow("version = 1.2.3")]
    [DataRow("sha256 = 0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [DataRow("")]
    public void Parse_MissingValue_ReturnsNull(string text)
    {
        ReleaseManifest.Parse(text).Should().BeNull();
    }

    [TestMethod]
    [DataRow("1.2.1", "1.2.0.0", true)]
    [DataRow("1.2.0", "1.2.0.0", false)]
    [DataRow("1.2.0", "1.10.0.0", false)]
    [DataRow("2.0.0", "1.9.9", true)]
    public void IsNewerThan_ComparesThreeNumbers(string published, string installed, bool newer)
    {
        new ReleaseManifest(Version.Parse(published), Hash).IsNewerThan(Version.Parse(installed)).Should().Be(newer);
    }
}

[TestClass]
public class SelfUpdaterTests
{
    private string _folder = null!;
    private string _exe = null!;

    [TestInitialize]
    public void CreateFolder()
    {
        _folder = Directory.CreateTempSubdirectory("SelfUpdaterTests").FullName;
        _exe = Path.Combine(_folder, "RugbyJunctionTrainTracker.exe");
        File.WriteAllText(_exe, "installed");
    }

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

    private sealed class FakeSite(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var name = request.RequestUri!.Segments[^1];
            return Task.FromResult(files.TryGetValue(name, out var content)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static Dictionary<string, byte[]> Release(string version, byte[] exe, byte[]? hashOf = null) => new()
    {
        ["version.txt"] = Encoding.UTF8.GetBytes(new ReleaseManifest(Version.Parse(version), Convert.ToHexStringLower(SHA256.HashData(hashOf ?? exe))).ToString()),
        ["RugbyJunctionTrainTracker.exe"] = exe,
    };

    private Task<int?> Update(Dictionary<string, byte[]> files, string installed, StringWriter output) =>
        new SelfUpdater(new HttpClient(new FakeSite(files)), "https://assets.example/software/consoleapp", output)
            .UpdateAndRelaunchAsync(_exe, Version.Parse(installed), []);

    [TestMethod]
    public async Task Update_SameVersion_DoesNothing()
    {
        var output = new StringWriter();

        var result = await Update(Release("1.2.0", "new"u8.ToArray()), "1.2.0.0", output);

        result.Should().BeNull();
        File.ReadAllText(_exe).Should().Be("installed");
        output.ToString().Should().Contain("1.2.0 is current");
    }

    [TestMethod]
    public async Task Update_HashMismatch_KeepsInstalledExe()
    {
        var output = new StringWriter();

        var result = await Update(Release("1.3.0", "new"u8.ToArray(), hashOf: "other"u8.ToArray()), "1.2.0", output);

        result.Should().BeNull();
        File.ReadAllText(_exe).Should().Be("installed");
        File.Exists(_exe + ".new").Should().BeFalse();
        output.ToString().Should().Contain("does not match");
    }

    [TestMethod]
    public async Task Update_SiteDown_KeepsInstalledExe()
    {
        var output = new StringWriter();

        var result = await Update(new Dictionary<string, byte[]>(), "1.2.0", output);

        result.Should().BeNull();
        File.ReadAllText(_exe).Should().Be("installed");
        output.ToString().Should().Contain("update check failed");
    }

    [TestMethod]
    public async Task Update_NewerVersion_ReplacesExeAndKeepsOld()
    {
        var output = new StringWriter();

        // The fake exe cannot start, so the relaunch reports a failure after the files are swapped.
        var result = await Update(Release("1.3.0", "new"u8.ToArray()), "1.2.0", output);

        result.Should().Be(1);
        File.ReadAllText(_exe).Should().Be("new");
        File.ReadAllText(_exe + ".old").Should().Be("installed");
        output.ToString().Should().Contain("Installed version 1.3.0");
    }
}
