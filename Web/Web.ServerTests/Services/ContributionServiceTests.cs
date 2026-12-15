using Moq;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.ServerTests.Services;

[TestClass]
public class ContributionServiceTests
{
    private static readonly DateTime Today = new(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IContributionRepository> _repository = new();
    private readonly Mock<IUserRepository> _userRepository = new();
    private readonly Mock<IBeaconRepository> _beaconRepository = new();

    // ---- Access summary ----

    [TestMethod]
    public void Summarize_NoContributions_IsNone()
    {
        var summary = ContributionService.Summarize([], Today);

        Assert.AreEqual(ContributionAccessStatus.None, summary.Status);
        Assert.AreEqual(0, summary.Count);
        Assert.IsNull(summary.LastReceivedOn);
    }

    [TestMethod]
    public void Summarize_ContributionThatSetsNoAccess_IsNone()
    {
        var summary = ContributionService.Summarize([Money(25, Today.AddDays(-10), ContributionAccessGrant.None)], Today);

        Assert.AreEqual(ContributionAccessStatus.None, summary.Status);
        Assert.AreEqual(25m, summary.MoneyTotal);
    }

    [TestMethod]
    public void Summarize_LatestEndDateWins()
    {
        var summary = ContributionService.Summarize(
        [
            Money(50, Today.AddDays(-400), ContributionAccessGrant.UntilDate, Today.AddDays(-35)),
            Money(50, Today.AddDays(-200), ContributionAccessGrant.UntilDate, Today.AddDays(165)),
        ], Today);

        Assert.AreEqual(ContributionAccessStatus.Current, summary.Status);
        Assert.AreEqual(Today.AddDays(165), summary.AccessUntil);
        Assert.AreEqual(100m, summary.MoneyTotal);
        Assert.AreEqual(Today.AddDays(-200), summary.LastReceivedOn);
    }

    [TestMethod]
    [DataRow(31, ContributionAccessStatus.Current)]
    [DataRow(30, ContributionAccessStatus.DueSoon)]
    [DataRow(0, ContributionAccessStatus.DueSoon)]
    [DataRow(-1, ContributionAccessStatus.Lapsed)]
    public void Summarize_EndDate_GivesCurrentDueSoonOrLapsed(int daysLeft, ContributionAccessStatus expected)
    {
        var summary = ContributionService.Summarize(
            [Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(daysLeft))], Today);

        Assert.AreEqual(expected, summary.Status);
        Assert.AreEqual(Today.AddDays(daysLeft), summary.AccessUntil);
    }

    [TestMethod]
    public void Summarize_NoExpiration_BeatsAnEndDate()
    {
        var summary = ContributionService.Summarize(
        [
            Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(100)),
            new Contribution { Kind = ContributionKind.HostFinder, ReceivedOn = Today.AddDays(-20), AccessGrant = ContributionAccessGrant.NoExpiration },
        ], Today);

        Assert.AreEqual(ContributionAccessStatus.NoExpiration, summary.Status);
        Assert.IsNull(summary.AccessUntil);
        Assert.AreEqual(1, summary.HostFinderCount);
    }

    [TestMethod]
    public void Summarize_HostingABeaconInService_IsHosting_AndBeatsNoExpiration()
    {
        var summary = ContributionService.Summarize(
        [
            Hosting(BeaconWith("Slinger", enabled: true), Today.AddDays(-40)),
            new Contribution { Kind = ContributionKind.Other, ReceivedOn = Today, AccessGrant = ContributionAccessGrant.NoExpiration },
        ], Today);

        Assert.AreEqual(ContributionAccessStatus.Hosting, summary.Status);
        Assert.AreEqual("WI - Slinger", summary.HostedBeaconName);
        Assert.AreEqual(Today.AddDays(-40), summary.HostingSince);
    }

    [TestMethod]
    public void Summarize_HostingADisabledBeacon_IsHostBeaconDisabled()
    {
        var summary = ContributionService.Summarize([Hosting(BeaconWith("Ackerville", enabled: false), Today.AddDays(-40))], Today);

        Assert.AreEqual(ContributionAccessStatus.HostBeaconDisabled, summary.Status);
        Assert.AreEqual("WI - Ackerville", summary.HostedBeaconName);
    }

    [TestMethod]
    public void Summarize_HostingARemovedBeacon_IsHostBeaconDisabled()
    {
        var summary = ContributionService.Summarize([Hosting(beacon: null, Today.AddDays(-40))], Today);

        Assert.AreEqual(ContributionAccessStatus.HostBeaconDisabled, summary.Status);
        Assert.IsNull(summary.HostedBeaconName);
    }

    [TestMethod]
    public void Summarize_HostingADisabledBeacon_IsCoveredByAnEndDateStillToCome()
    {
        var summary = ContributionService.Summarize(
        [
            Hosting(BeaconWith("Ackerville", enabled: false), Today.AddDays(-40)),
            Money(25, Today.AddDays(-10), ContributionAccessGrant.UntilDate, Today.AddDays(200)),
        ], Today);

        Assert.AreEqual(ContributionAccessStatus.Current, summary.Status);
    }

    [TestMethod]
    public void Summarize_HostingEnded_CountsUntilTheDayItEnded()
    {
        var ended = Hosting(BeaconWith("Slinger", enabled: true), Today.AddDays(-300));
        ended.EndedOn = Today.AddDays(-5);

        var summary = ContributionService.Summarize([ended], Today);

        Assert.AreEqual(ContributionAccessStatus.Lapsed, summary.Status);
        Assert.AreEqual(Today.AddDays(-5), summary.AccessUntil);
    }

    [TestMethod]
    public void Summarize_CountsHardwareSeparatelyFromMoney()
    {
        var summary = ContributionService.Summarize(
        [
            Money(40, Today, ContributionAccessGrant.None),
            new Contribution { Kind = ContributionKind.Hardware, ReceivedOn = Today, Amount = 150, Description = "PC" },
            new Contribution { Kind = ContributionKind.Hardware, ReceivedOn = Today, Description = "Antenna" },
        ], Today);

        Assert.AreEqual(3, summary.Count);
        Assert.AreEqual(40m, summary.MoneyTotal);
        Assert.AreEqual(2, summary.HardwareCount);
        Assert.AreEqual(150m, summary.HardwareValueTotal);
    }

    [TestMethod]
    [DataRow("Admin")]
    [DataRow("Custodian")]
    public void SummarizeForUser_AdminOrCustodian_IsExempt_AndKeepsTotals(string role)
    {
        var summary = ContributionService.SummarizeForUser(
            UserWithRole(role),
            [Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(-1))],
            Today);

        Assert.AreEqual(ContributionAccessStatus.Exempt, summary.Status);
        Assert.IsNull(summary.AccessUntil);
        Assert.AreEqual(25m, summary.MoneyTotal);
    }

    [TestMethod]
    public void SummarizeForUser_OrdinaryUser_IsNotExempt()
    {
        var summary = ContributionService.SummarizeForUser(
            UserWithRole("User"),
            [Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(-1))],
            Today);

        Assert.AreEqual(ContributionAccessStatus.Lapsed, summary.Status);
    }

    [TestMethod]
    public async Task GetSummaries_GivesEveryUserASummary_FromOneRead()
    {
        _repository.Setup(r => r.GetAllAsync()).ReturnsAsync(
        [
            WithUser(Money(25, Today, ContributionAccessGrant.UntilDate, Today.AddDays(365)), 1),
            WithUser(Money(10, Today, ContributionAccessGrant.None), null),
        ]);

        var summaries = await CreateService().GetSummariesAsync([UserWithRole("User", 1), UserWithRole("User", 2), UserWithRole("Admin", 3)]);

        Assert.AreEqual(ContributionAccessStatus.Current, summaries[1].Status);
        Assert.AreEqual(ContributionAccessStatus.None, summaries[2].Status);
        Assert.AreEqual(ContributionAccessStatus.Exempt, summaries[3].Status);
        _repository.Verify(r => r.GetAllAsync(), Times.Once);
    }

    // ---- Sign-in block ----

    [TestMethod]
    [DataRow(-1, "User", true, DisplayName = "Lapsed user is blocked")]
    [DataRow(10, "User", false, DisplayName = "Current user is not blocked")]
    [DataRow(-1, "Admin", false, DisplayName = "Lapsed Admin is not blocked")]
    [DataRow(-1, "Custodian", false, DisplayName = "Lapsed Custodian is not blocked")]
    public async Task IsAccessLapsed_BlocksOnlyLapsedUsersWhoAreNotExempt(int daysLeft, string role, bool expected)
    {
        var user = UserWithRole(role, 5);
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync(
            [Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(daysLeft))]);

        Assert.AreEqual(expected, await CreateService().IsAccessLapsedAsync(user));
    }

    [TestMethod]
    public async Task IsAccessLapsed_UserWithNoContribution_IsNotBlocked()
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync([]);

        Assert.IsFalse(await CreateService().IsAccessLapsedAsync(UserWithRole("User", 5)));
    }

    [TestMethod]
    public async Task IsAccessLapsed_HostWhoseBeaconIsDisabled_IsNotBlocked()
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync([Hosting(BeaconWith("Ackerville", enabled: false), Today.AddDays(-40))]);

        Assert.IsFalse(await CreateService().IsAccessLapsedAsync(UserWithRole("User", 5)));
    }

    // ---- Create and update ----

    [TestMethod]
    public async Task Create_Money_CopiesNameStampsRecorderAndKeepsTheDay()
    {
        Contribution? added = null;
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>()))
            .Callback((Contribution c) => added = c)
            .ReturnsAsync((Contribution c) => c);
        var service = CreateService();

        var result = await service.CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.Money,
            ReceivedOn = new DateTime(2026, 12, 1),
            Amount = 25,
            PaymentMethod = " Venmo ",
            BeaconID = null,
            AccessGrant = ContributionAccessGrant.UntilDate,
            AccessUntil = new DateTime(2027, 12, 1),
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.IsNotNull(added);
        Assert.AreEqual(7, added.UserID);
        Assert.AreEqual("Sue Baker", added.ContributorName);
        Assert.AreEqual(99, added.RecordedByUserID);
        Assert.AreEqual("Venmo", added.PaymentMethod);
        Assert.AreEqual(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), added.ReceivedOn);
        Assert.AreEqual(DateTimeKind.Utc, added.ReceivedOn.Kind);
        Assert.AreEqual(DateTimeKind.Utc, added.AccessUntil!.Value.Kind);
    }

    [TestMethod]
    public async Task Create_UnknownUser_IsRefused()
    {
        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 404,
            Kind = ContributionKind.Money,
            ReceivedOn = Today,
            Amount = 25,
        }, Recorder());

        CollectionAssert.Contains(result.Errors.ToList(), "User not found.");
        _repository.Verify(r => r.AddAsync(It.IsAny<Contribution>()), Times.Never);
    }

    [TestMethod]
    [DataRow(ContributionKind.Money, null, null, null, ContributionAccessGrant.None, "Enter an amount greater than zero.")]
    [DataRow(ContributionKind.Hardware, null, null, null, ContributionAccessGrant.None, "Describe the hardware donated.")]
    [DataRow(ContributionKind.HostFinder, null, null, null, ContributionAccessGrant.None, "Choose the beacon at the host they found.")]
    [DataRow(ContributionKind.BeaconHost, null, null, null, ContributionAccessGrant.WhileHosting, "Choose the beacon they host.")]
    [DataRow(ContributionKind.Other, null, null, null, ContributionAccessGrant.None, "Describe the contribution.")]
    [DataRow(ContributionKind.Money, 25.0, null, null, ContributionAccessGrant.WhileHosting, "Only a beacon host can have access while hosting.")]
    [DataRow(ContributionKind.Money, 25.0, null, null, ContributionAccessGrant.UntilDate, "Enter the date access lasts until.")]
    [DataRow(ContributionKind.Money, 25.0, null, -1, ContributionAccessGrant.UntilDate, "Access cannot end before the contribution was received.")]
    [DataRow(ContributionKind.Hardware, -5.0, "PC", null, ContributionAccessGrant.None, "The amount cannot be negative.")]
    public async Task Create_InvalidInput_IsRefused(
        ContributionKind kind, double? amount, string? description, int? accessUntilDays, ContributionAccessGrant grant, string expectedError)
    {
        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = kind,
            ReceivedOn = Today,
            Amount = amount.HasValue ? (decimal)amount.Value : null,
            Description = description,
            AccessGrant = grant,
            AccessUntil = accessUntilDays.HasValue ? Today.AddDays(accessUntilDays.Value) : null,
        }, Recorder());

        CollectionAssert.Contains(result.Errors.ToList(), expectedError);
        _repository.Verify(r => r.AddAsync(It.IsAny<Contribution>()), Times.Never);
    }

    [TestMethod]
    public async Task Create_BeaconHostThatStoppedBeforeItStarted_IsRefused()
    {
        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.BeaconHost,
            ReceivedOn = Today,
            EndedOn = Today.AddDays(-1),
            BeaconID = 3,
            AccessGrant = ContributionAccessGrant.WhileHosting,
        }, Recorder());

        CollectionAssert.Contains(result.Errors.ToList(), "Hosting cannot stop before it started.");
    }

    [TestMethod]
    public async Task Create_UnknownBeacon_IsRefused()
    {
        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.BeaconHost,
            ReceivedOn = Today,
            BeaconID = 404,
            AccessGrant = ContributionAccessGrant.WhileHosting,
        }, Recorder());

        CollectionAssert.Contains(result.Errors.ToList(), "Beacon not found.");
    }

    [TestMethod]
    public async Task Create_ClearsFieldsThatDoNotApplyToTheKind()
    {
        Contribution? added = null;
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>()))
            .Callback((Contribution c) => added = c)
            .ReturnsAsync((Contribution c) => c);

        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.HostFinder,
            ReceivedOn = Today,
            Amount = 99,
            PaymentMethod = "PayPal",
            EndedOn = Today.AddDays(5),
            Description = "Hartford feed mill",
            BeaconID = 3,
            AccessGrant = ContributionAccessGrant.NoExpiration,
            AccessUntil = Today.AddDays(30),
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.IsNull(added!.Amount);
        Assert.IsNull(added.PaymentMethod);
        Assert.IsNull(added.Description);
        Assert.AreEqual(3, added.BeaconID);
        Assert.IsNull(added.EndedOn);
        Assert.IsNull(added.AccessUntil);
    }

    [TestMethod]
    public async Task Create_Hardware_KeepsNoBeacon()
    {
        Contribution? added = null;
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>()))
            .Callback((Contribution c) => added = c)
            .ReturnsAsync((Contribution c) => c);

        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.Hardware,
            ReceivedOn = Today,
            Description = "Dell OptiPlex 7050",
            BeaconID = 404,
            AccessGrant = ContributionAccessGrant.None,
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.IsNull(added!.BeaconID);
    }

    [TestMethod]
    public async Task Update_Missing_IsNotFound()
    {
        var result = await CreateService().UpdateAsync(404, new SaveContributionDTO { Kind = ContributionKind.Money, ReceivedOn = Today, Amount = 5 }, Recorder());

        Assert.IsTrue(result.NotFound);
    }

    [TestMethod]
    public async Task Update_KeepsTheUserAndRefreshesTheirName()
    {
        var existing = new Contribution
        {
            ID = 5,
            UserID = 7,
            User = new User { ID = 7, FirstName = "Susan", LastName = "Baker", Email = "s@example.com" },
            ContributorName = "Sue Baker",
            Kind = ContributionKind.Money,
            ReceivedOn = Today,
            Amount = 10,
        };
        _repository.Setup(r => r.GetByIdAsync(5)).ReturnsAsync(existing);
        Contribution? saved = null;
        _repository.Setup(r => r.UpdateAsync(It.IsAny<Contribution>()))
            .Callback((Contribution c) => saved = c)
            .ReturnsAsync((Contribution c) => c);

        var result = await CreateService().UpdateAsync(5, new SaveContributionDTO
        {
            UserID = 123,
            Kind = ContributionKind.Money,
            ReceivedOn = Today,
            Amount = 20,
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.AreEqual(7, saved!.UserID);
        Assert.AreEqual("Susan Baker", saved.ContributorName);
        Assert.AreEqual(20m, saved.Amount);
    }

    // ---- Helpers ----

    private ContributionService CreateService()
    {
        _userRepository.Setup(r => r.GetByIdAsync(7))
            .ReturnsAsync(new User { ID = 7, FirstName = "Sue", LastName = "Baker", Email = "sue@example.com", UserRoles = [] });
        _beaconRepository.Setup(r => r.GetByIdAsync(3)).ReturnsAsync(BeaconWith("Slinger", enabled: true));

        var time = new Mock<ITimeProvider>();
        time.Setup(t => t.UtcNow).Returns(Today.AddHours(15));

        return new ContributionService(_repository.Object, _userRepository.Object, _beaconRepository.Object, time.Object);
    }

    private static User Recorder() => new() { ID = 99, FirstName = "Todd", LastName = "Admin", Email = "admin@example.com" };

    private static User UserWithRole(string role, int id = 1) => new()
    {
        ID = id,
        Email = $"user{id}@example.com",
        UserRoles = [new UserRole { Role = new Role { RoleName = role }, User = null!, AssignedAt = Today }],
    };

    private static Contribution Money(decimal amount, DateTime receivedOn, ContributionAccessGrant grant, DateTime? accessUntil = null) => new()
    {
        Kind = ContributionKind.Money,
        Amount = amount,
        ReceivedOn = receivedOn,
        AccessGrant = grant,
        AccessUntil = accessUntil,
    };

    private static Contribution Hosting(Beacon? beacon, DateTime since) => new()
    {
        Kind = ContributionKind.BeaconHost,
        ReceivedOn = since,
        Beacon = beacon,
        BeaconID = beacon?.ID,
        AccessGrant = ContributionAccessGrant.WhileHosting,
    };

    private static Contribution WithUser(Contribution contribution, int? userId)
    {
        contribution.UserID = userId;
        return contribution;
    }

    private static Beacon BeaconWith(string name, bool enabled) => new()
    {
        ID = 3,
        Name = name,
        BeaconRailroads = [new BeaconRailroad { BeaconID = 3, SubdivisionID = 1, Enabled = enabled }],
    };
}
