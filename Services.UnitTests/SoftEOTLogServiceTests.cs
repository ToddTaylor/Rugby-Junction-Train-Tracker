namespace Services.UnitTests;

[TestClass]
public class SoftEOTLogServiceTests
{
    private sealed class Recorder
    {
        public List<string> Packets { get; } = new();

        public void OnPacket(object? sender, string packet) => Packets.Add(packet);
    }

    private sealed class Faulty
    {
        public void OnPacket(object? sender, string packet) => throw new FormatException("TRID is not a number");
    }

    [TestMethod]
    public void AHandlerThatThrows_DoesNotHideThePacketFromTheHandlersAfterIt()
    {
        var before = new Recorder();
        var after = new Recorder();
        var log = new List<string>();
        EventHandler<string>? handlers = null;
        handlers += before.OnPacket;
        handlers += new Faulty().OnPacket;
        handlers += after.OnPacket;

        SoftEOTLogService.InvokeEachHandler(handlers, "packet-1", log.Add);

        CollectionAssert.AreEqual(new[] { "packet-1" }, before.Packets);
        CollectionAssert.AreEqual(new[] { "packet-1" }, after.Packets);
        Assert.AreEqual(1, log.Count);
        StringAssert.Contains(log[0], nameof(Faulty));
        StringAssert.Contains(log[0], "TRID is not a number");
    }

    [TestMethod]
    public void NoHandlers_DoesNothing()
    {
        SoftEOTLogService.InvokeEachHandler<string>(null, "packet-1", _ => Assert.Fail("Nothing should be logged."));
    }

    [TestMethod]
    public void DeleteOldLogFiles_KeepsTheNewestLogForEachProgram_IncludingTrainSdrDecoders()
    {
        var directory = Directory.CreateTempSubdirectory("rj-logs-").FullName;
        try
        {
            string Write(string name, int daysAgo)
            {
                var path = Path.Combine(directory, name);
                File.WriteAllText(path, "");
                File.SetLastWriteTime(path, DateTime.Now.AddDays(-daysAgo));
                return path;
            }

            var oldDpu1 = Write("dpu1_20261219.log", 2);
            var newDpu1 = Write("dpu1_20261221.log", 0);
            var oldDpu = Write("dpu_20261220.log", 1);
            var newDpu = Write("dpu_20261221.log", 0);
            var oldHotEot = Write("hoteot_20261220.log", 1);
            var newHotEot = Write("hoteot_20261221.log", 0);
            var unknown = Write("other_20261221.log", 0);

            SoftEOTLogService.DeleteOldLogFiles(directory);

            Assert.IsTrue(File.Exists(newDpu1));
            Assert.IsTrue(File.Exists(newDpu));
            Assert.IsTrue(File.Exists(newHotEot));
            Assert.IsFalse(File.Exists(oldDpu1));
            Assert.IsFalse(File.Exists(oldDpu));
            Assert.IsFalse(File.Exists(oldHotEot));
            Assert.IsFalse(File.Exists(unknown));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
