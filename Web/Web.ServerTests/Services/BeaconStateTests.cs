using Web.Server.Entities;
using Web.Server.Services;

namespace Web.ServerTests.Services;

[TestClass]
public class BeaconStateTests
{
    [TestMethod]
    [DataRow("WI", "WI")]
    [DataRow(" mn ", "MN")]
    public void TryNormalize_TwoLetters_IsAcceptedInUpperCase(string input, string expected)
    {
        Assert.IsTrue(BeaconState.TryNormalize(input, out var state, out var error));
        Assert.AreEqual(expected, state);
        Assert.IsNull(error);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("W")]
    [DataRow("WIS")]
    [DataRow("W1")]
    public void TryNormalize_AnythingElse_IsRefused(string? input)
    {
        Assert.IsFalse(BeaconState.TryNormalize(input, out _, out var error));
        StringAssert.Contains(error, "two-letter");
    }

    [TestMethod]
    public void Label_PutsTheStateBeforeTheName()
    {
        Assert.AreEqual("WI - Owen", BeaconState.Label(new Beacon { Name = "Owen", State = "WI" }));
        Assert.AreEqual("Owen", BeaconState.Label(new Beacon { Name = "Owen", State = "" }));
    }
}
