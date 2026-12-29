using Microsoft.EntityFrameworkCore;
using Moq;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.ServerTests.Repositories;

[TestClass]
public class PassengerMapPinRepositoryTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);

    private static async Task<TelemetryDbContext> CreateSqliteContextAsync()
    {
        var options = new DbContextOptionsBuilder<TelemetryDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        var context = new TelemetryDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private static PassengerMapPin Pin(string trainId, string trainNum, string? nextStation = null) => new()
    {
        Provider = "Amtrak",
        RouteName = "Empire Builder",
        TrainNum = trainNum,
        TrainId = trainId,
        Heading = "Westbound",
        Latitude = 44,
        Longitude = -91,
        Velocity = 60,
        NextStationCode = nextStation,
        UpdatedAt = Now,
    };

    private static ITimeProvider TimeProviderAt(DateTime now)
    {
        var provider = new Mock<ITimeProvider>();
        provider.Setup(p => p.UtcNow).Returns(now);
        return provider.Object;
    }

    [TestMethod]
    public async Task DeleteByTrainNumberExceptAsync_DeletesOnlyOtherRunsOfThatTrainNumber()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new PassengerMapPinRepository(context, TimeProviderAt(Now));
        await repository.UpsertAsync(Pin("7-1", "7"));
        await repository.UpsertAsync(Pin("7-13", "7"));
        await repository.UpsertAsync(Pin("7-19", "7"));
        await repository.UpsertAsync(Pin("8-1", "8"));

        var deleted = await repository.DeleteByTrainNumberExceptAsync("7", ["7-19"]);

        CollectionAssert.AreEquivalent(new[] { "7-1", "7-13" }, deleted.ToArray());
        context.ChangeTracker.Clear();
        CollectionAssert.AreEquivalent(new[] { "7-19", "8-1" }, (await repository.GetAllAsync()).Select(p => p.TrainId).ToArray());
    }

    [TestMethod]
    public async Task DeleteStaleByTrainNumberAsync_DeletesOnlyOldReportsOfThatTrainNumber()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new PassengerMapPinRepository(context, TimeProviderAt(Now));
        var old = Pin("7-1", "7");
        old.UpdatedAt = Now.AddMinutes(-15);
        var otherTrain = Pin("8-1", "8");
        otherTrain.UpdatedAt = Now.AddMinutes(-15);
        await repository.UpsertAsync(old);
        await repository.UpsertAsync(Pin("7-19", "7"));
        await repository.UpsertAsync(otherTrain);

        var deleted = await repository.DeleteStaleByTrainNumberAsync("7", Now.AddMinutes(-15));

        CollectionAssert.AreEqual(new[] { "7-1" }, deleted.ToArray());
        context.ChangeTracker.Clear();
        CollectionAssert.AreEquivalent(new[] { "7-19", "8-1" }, (await repository.GetAllAsync()).Select(p => p.TrainId).ToArray());
    }

    [TestMethod]
    public async Task UpsertAsync_StoresTheNextStationCode()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new PassengerMapPinRepository(context, TimeProviderAt(Now));
        await repository.UpsertAsync(Pin("7-19", "7", "STN"));
        await repository.UpsertAsync(Pin("7-19", "7", "MOT"));

        context.ChangeTracker.Clear();
        var stored = await repository.GetByTrainIdAsync("7-19");

        Assert.AreEqual("MOT", stored!.NextStationCode);
        Assert.AreEqual(DateTimeKind.Utc, stored.UpdatedAt.Kind);
    }
}
