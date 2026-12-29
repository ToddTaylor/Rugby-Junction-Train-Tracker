using Microsoft.EntityFrameworkCore;
using Moq;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.ServerTests.Repositories;

[TestClass]
public class ContributionRepositoryTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public async Task Add_StoresAndReadsBackTheContribution()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new ContributionRepository(context, TimeProviderAt(Now));

        await repository.AddAsync(NewContribution(userId: 2, beaconId: 1));
        context.ChangeTracker.Clear();

        var stored = (await repository.GetByUserIdAsync(2)).Single();
        Assert.AreEqual(ContributionKind.Hardware, stored.Kind);
        Assert.AreEqual(150.25m, stored.Amount);
        Assert.AreEqual(DateTimeKind.Utc, stored.ReceivedOn.Kind);
        Assert.AreEqual(new DateTime(2026, 3, 12, 0, 0, 0, DateTimeKind.Utc), stored.ReceivedOn);
        Assert.AreEqual("Rugby Junction", stored.Beacon!.Name);
        Assert.AreEqual("Sue", stored.User!.FirstName);
        Assert.AreEqual(Now, stored.CreatedAt);
    }

    [TestMethod]
    public async Task DeletingTheUser_KeepsTheContributionUnderTheCopiedName()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new ContributionRepository(context, TimeProviderAt(Now));
        var added = await repository.AddAsync(NewContribution(userId: 2, beaconId: 1));
        context.ChangeTracker.Clear();

        await new UserRepository(context, TimeProviderAt(Now)).DeleteAsync(2);
        context.ChangeTracker.Clear();

        var stored = await repository.GetByIdAsync(added.ID);
        Assert.IsNotNull(stored);
        Assert.IsNull(stored.UserID);
        Assert.AreEqual("Sue Baker", stored.ContributorName);
    }

    [TestMethod]
    public async Task DeletingTheBeacon_KeepsTheContributionWithoutIt()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new ContributionRepository(context, TimeProviderAt(Now));
        var added = await repository.AddAsync(NewContribution(userId: 2, beaconId: 1));
        context.ChangeTracker.Clear();

        context.Beacons.Remove(await context.Beacons.SingleAsync(b => b.ID == 1));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var stored = await repository.GetByIdAsync(added.ID);
        Assert.IsNotNull(stored);
        Assert.IsNull(stored.BeaconID);
    }

    [TestMethod]
    public async Task Update_ChangesFieldsButNotTheUser()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new ContributionRepository(context, TimeProviderAt(Now));
        var added = await repository.AddAsync(NewContribution(userId: 2, beaconId: 1));
        context.ChangeTracker.Clear();

        var change = NewContribution(userId: 1, beaconId: null);
        change.ID = added.ID;
        change.Amount = 10;
        change.Description = "Antenna";
        var saved = await new ContributionRepository(context, TimeProviderAt(Now.AddHours(1))).UpdateAsync(change);
        context.ChangeTracker.Clear();

        Assert.IsNotNull(saved);
        var stored = await repository.GetByIdAsync(added.ID);
        Assert.AreEqual(2, stored!.UserID);
        Assert.AreEqual(10m, stored.Amount);
        Assert.AreEqual("Antenna", stored.Description);
        Assert.IsNull(stored.BeaconID);
        Assert.AreEqual(Now.AddHours(1), stored.LastUpdate);
    }

    [TestMethod]
    public async Task Update_SavesTheExemptionReason()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new ContributionRepository(context, TimeProviderAt(Now));
        var exemption = NewContribution(userId: 2, beaconId: null);
        exemption.Kind = ContributionKind.Exemption;
        exemption.ExemptionReason = ContributionExemptionReason.Minor;
        var added = await repository.AddAsync(exemption);
        context.ChangeTracker.Clear();

        added.ExemptionReason = ContributionExemptionReason.UnableToContribute;
        await repository.UpdateAsync(added);
        context.ChangeTracker.Clear();

        var stored = await repository.GetByIdAsync(added.ID);
        Assert.AreEqual(ContributionExemptionReason.UnableToContribute, stored!.ExemptionReason);
    }

    [TestMethod]
    public async Task GetAll_IsNewestFirst()
    {
        await using var context = await CreateSqliteContextAsync();
        var repository = new ContributionRepository(context, TimeProviderAt(Now));
        var older = NewContribution(userId: 2, beaconId: null);
        older.ReceivedOn = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await repository.AddAsync(older);
        await repository.AddAsync(NewContribution(userId: 2, beaconId: null));
        context.ChangeTracker.Clear();

        var all = await repository.GetAllAsync();

        Assert.AreEqual(2, all.Count);
        Assert.IsTrue(all[0].ReceivedOn > all[1].ReceivedOn);
    }

    private static Contribution NewContribution(int userId, int? beaconId) => new()
    {
        UserID = userId,
        ContributorName = "Sue Baker",
        Kind = ContributionKind.Hardware,
        ReceivedOn = new DateTime(2026, 3, 12, 0, 0, 0, DateTimeKind.Utc),
        Amount = 150.25m,
        Description = "Dell OptiPlex 7050",
        BeaconID = beaconId,
        AccessGrant = ContributionAccessGrant.UntilDate,
        AccessUntil = new DateTime(2027, 3, 12, 0, 0, 0, DateTimeKind.Utc),
        RecordedByUserID = 1,
    };

    private static ITimeProvider TimeProviderAt(DateTime utcNow)
    {
        var mock = new Mock<ITimeProvider>();
        mock.Setup(t => t.UtcNow).Returns(utcNow);
        return mock.Object;
    }

    private static async Task<TelemetryDbContext> CreateSqliteContextAsync()
    {
        var options = new DbContextOptionsBuilder<TelemetryDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        var context = new TelemetryDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        context.Users.Add(new User { ID = 1, FirstName = "Test", LastName = "Owner", Email = "owner@example.com", IsActive = true, CreatedAt = Now, LastUpdate = Now, UserRoles = [] });
        context.Users.Add(new User { ID = 2, FirstName = "Sue", LastName = "Baker", Email = "sue@example.com", IsActive = true, CreatedAt = Now, LastUpdate = Now, UserRoles = [] });
        await context.SaveChangesAsync();

        context.Beacons.Add(new Beacon { ID = 1, Name = "Rugby Junction", OwnerID = 1, CreatedAt = Now, LastUpdate = Now });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        return context;
    }
}
