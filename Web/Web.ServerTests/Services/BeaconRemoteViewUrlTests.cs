using Web.Server.Entities;
using Web.Server.Services;

namespace Web.ServerTests.Services;

[TestClass]
public class BeaconRemoteViewUrlTests
{
    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void TryNormalize_Blank_MeansNone(string? input)
    {
        Assert.IsTrue(BeaconRemoteViewUrl.TryNormalize(input, out var url, out var error));
        Assert.IsNull(url);
        Assert.IsNull(error);
    }

    [TestMethod]
    [DataRow("https://vdo.ninja/?view=WIOSHKOSH", "https://vdo.ninja/?view=WIOSHKOSH")]
    [DataRow("  http://192.168.1.20:8080/view  ", "http://192.168.1.20:8080/view")]
    public void TryNormalize_WebAddress_IsTrimmed(string input, string expected)
    {
        Assert.IsTrue(BeaconRemoteViewUrl.TryNormalize(input, out var url, out _));
        Assert.AreEqual(expected, url);
    }

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow("data:text/html,hi")]
    [DataRow("vdo.ninja/?view=WIOSHKOSH")]
    [DataRow("/relative/path")]
    public void TryNormalize_NotAnHttpAddress_IsRefused(string input)
    {
        Assert.IsFalse(BeaconRemoteViewUrl.TryNormalize(input, out var url, out var error));
        Assert.IsNull(url);
        Assert.IsNotNull(error);
    }

    [TestMethod]
    public void TryNormalize_TooLong_IsRefused()
    {
        var input = "https://vdo.ninja/?view=" + new string('A', BeaconRemoteViewUrl.MaxLength);

        Assert.IsFalse(BeaconRemoteViewUrl.TryNormalize(input, out _, out var error));
        StringAssert.Contains(error, BeaconRemoteViewUrl.MaxLength.ToString());
    }

    [TestMethod]
    public void CanView_NobodySignedIn_IsFalse()
    {
        Assert.IsFalse(BeaconRemoteViewUrl.CanView(null, CreateBeacon(custodianId: 7)));
    }

    [TestMethod]
    public void CanView_InactiveAdmin_IsFalse()
    {
        var user = CreateUser(1, "Admin");
        user.IsActive = false;

        Assert.IsFalse(BeaconRemoteViewUrl.CanView(user, CreateBeacon(custodianId: 7)));
    }

    [TestMethod]
    [DataRow(1, "Admin", true)]
    [DataRow(7, "Custodian", true)]
    [DataRow(8, "Custodian", false)]
    [DataRow(7, "User", false)]
    public void CanView_ByRole(int userId, string roleName, bool expected)
    {
        Assert.AreEqual(expected, BeaconRemoteViewUrl.CanView(CreateUser(userId, roleName), CreateBeacon(custodianId: 7)));
    }

    private static Beacon CreateBeacon(int custodianId) => new()
    {
        ID = 4,
        Name = "Oshkosh",
        BeaconRailroads = [new BeaconRailroad { Subdivision = new Subdivision { CustodianId = custodianId } }],
    };

    private static User CreateUser(int id, string roleName) => new()
    {
        ID = id,
        IsActive = true,
        UserRoles = [new UserRole { Role = new Role { RoleName = roleName }, User = null!, AssignedAt = DateTime.UtcNow }],
    };
}
