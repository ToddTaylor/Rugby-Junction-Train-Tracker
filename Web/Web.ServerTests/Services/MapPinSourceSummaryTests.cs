using Web.Server.DTOs;
using Web.Server.Services;

namespace Web.ServerTests.Services;

[TestClass]
public class MapPinSourceSummaryTests
{
    [TestMethod]
    public void Apply_ListsTheTypesAndTheOneHeardLast()
    {
        var mapPin = MapPin(
            new AddressDTO { AddressID = 1, Source = "HOT", IsActive = false },
            new AddressDTO { AddressID = 2, Source = "dpu ", IsActive = true },
            new AddressDTO { AddressID = 3, Source = "DPU", IsActive = false });

        MapPinSourceSummary.Apply(mapPin);

        CollectionAssert.AreEqual(new[] { "DPU", "HOT" }, mapPin.AddressSourceTypes);
        Assert.IsTrue(mapPin.HasDpu);
        Assert.AreEqual("DPU", mapPin.ActiveSourceType);
    }

    [TestMethod]
    public void Apply_NoAddresses_IsEmpty()
    {
        var mapPin = MapPin();

        MapPinSourceSummary.Apply(mapPin);

        Assert.AreEqual(0, mapPin.AddressSourceTypes.Count);
        Assert.IsFalse(mapPin.HasDpu);
        Assert.IsNull(mapPin.ActiveSourceType);
    }

    private static MapPinDTO MapPin(params AddressDTO[] addresses) => new()
    {
        ID = 1,
        BeaconID = 1,
        BeaconName = "Sussex",
        CreatedAt = DateTime.UtcNow,
        LastUpdate = DateTime.UtcNow,
        Latitude = 0,
        Longitude = 0,
        Milepost = 0,
        Addresses = [.. addresses],
    };
}
