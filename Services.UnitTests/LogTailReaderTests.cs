namespace Services.UnitTests;

[TestClass]
public class LogTailReaderTests
{
    private readonly string _path = Path.GetTempFileName();
    private readonly LogTailReader _reader = new();

    [TestCleanup]
    public void Cleanup() => File.Delete(_path);

    [TestMethod]
    public void ALineWrittenInTwoParts_IsReadOnceAndWhole()
    {
        File.AppendAllText(_path, "first\r\nsec");
        AssertRead("first");

        File.AppendAllText(_path, "ond\r\n");
        AssertRead("second");
        AssertRead();
    }

    [TestMethod]
    public void ALineEndingSplitAcrossReads_AddsNoCharacterToTheLine()
    {
        File.AppendAllText(_path, "first\r");
        AssertRead();

        File.AppendAllText(_path, "\nsecond\r\n");
        AssertRead("first", "second");
    }

    [TestMethod]
    public void ALastLineWithoutALineEnding_IsReadOnceTheFileStopsGrowing()
    {
        File.AppendAllText(_path, "first\r\nsecond");
        AssertRead("first");
        AssertRead("second");
        AssertRead();

        File.AppendAllText(_path, "\r\nthird\r\n");
        AssertRead("", "third");
    }

    [TestMethod]
    public void ALineThatIsStillGrowing_IsHeld()
    {
        File.AppendAllText(_path, "a");
        AssertRead();
        File.AppendAllText(_path, "b");
        AssertRead();
        File.AppendAllText(_path, "c\n");
        AssertRead("abc");
    }

    [TestMethod]
    public void Reset_ReadsTheFileFromItsStart()
    {
        File.AppendAllText(_path, "first\n");
        AssertRead("first");
        _reader.Reset();
        AssertRead("first");
    }

    private void AssertRead(params string[] expected)
    {
        var lines = new List<string>();
        _reader.ReadNewLines(_path, lines.Add);
        CollectionAssert.AreEqual(expected, lines);
    }
}
