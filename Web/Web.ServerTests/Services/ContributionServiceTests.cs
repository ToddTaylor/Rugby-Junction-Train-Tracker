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
    [DataRow(31, ContributionAccessStatus.Current)]
    [DataRow(30, ContributionAccessStatus.DueSoon)]
    [DataRow(-1, ContributionAccessStatus.Lapsed)]
    public void Summarize_MinorExemption_RunsOutLikeAnEndDate_AndSaysWhy(int daysLeft, ContributionAccessStatus expected)
    {
        var summary = ContributionService.Summarize(
            [Exemption(ContributionExemptionReason.Minor, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(daysLeft))], Today);

        Assert.AreEqual(expected, summary.Status);
        Assert.AreEqual(Today.AddDays(daysLeft), summary.AccessUntil);
        Assert.AreEqual(ContributionExemptionReason.Minor, summary.ExemptionReason);
        Assert.AreEqual(1, summary.ExemptionCount);
        Assert.AreEqual(1, summary.Count);
    }

    [TestMethod]
    public void Summarize_LifetimeExemption_IsNoExpiration_AndSaysWhy()
    {
        var summary = ContributionService.Summarize(
            [Exemption(ContributionExemptionReason.UnableToContribute, Today.AddDays(-30), ContributionAccessGrant.NoExpiration)], Today);

        Assert.AreEqual(ContributionAccessStatus.NoExpiration, summary.Status);
        Assert.AreEqual(ContributionExemptionReason.UnableToContribute, summary.ExemptionReason);
    }

    [TestMethod]
    public void Summarize_SomethingGiven_WinsOverAnExemptionThatGivesTheSameAccess()
    {
        var summary = ContributionService.Summarize(
        [
            Exemption(ContributionExemptionReason.Discretionary, Today.AddDays(-30), ContributionAccessGrant.NoExpiration),
            new Contribution { Kind = ContributionKind.HostFinder, ReceivedOn = Today.AddDays(-20), AccessGrant = ContributionAccessGrant.NoExpiration },
        ], Today);

        Assert.AreEqual(ContributionAccessStatus.NoExpiration, summary.Status);
        Assert.IsNull(summary.ExemptionReason);
    }

    [TestMethod]
    public void Summarize_DonationThatOutlastsAnExemption_IsNotShownAsExempt()
    {
        var summary = ContributionService.Summarize(
        [
            Exemption(ContributionExemptionReason.Minor, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(65)),
            Money(25, Today.AddDays(-10), ContributionAccessGrant.UntilDate, Today.AddDays(355)),
        ], Today);

        Assert.AreEqual(ContributionAccessStatus.Current, summary.Status);
        Assert.AreEqual(Today.AddDays(355), summary.AccessUntil);
        Assert.IsNull(summary.ExemptionReason);
    }

    [TestMethod]
    public void Summarize_ExemptionThatOutlastsADonation_IsShownAsExempt()
    {
        var summary = ContributionService.Summarize(
        [
            Money(25, Today.AddDays(-400), ContributionAccessGrant.UntilDate, Today.AddDays(-35)),
            Exemption(ContributionExemptionReason.Minor, Today.AddDays(-30), ContributionAccessGrant.UntilDate, Today.AddDays(335)),
        ], Today);

        Assert.AreEqual(ContributionAccessStatus.Current, summary.Status);
        Assert.AreEqual(ContributionExemptionReason.Minor, summary.ExemptionReason);
    }

    [TestMethod]
    [DataRow(ContributionExemptionReason.Minor, AccessLapseReason.MinorReviewDue)]
    [DataRow(ContributionExemptionReason.UnableToContribute, AccessLapseReason.ExemptionEnded)]
    [DataRow(ContributionExemptionReason.Discretionary, AccessLapseReason.ExemptionEnded)]
    public async Task IsAccessLapsed_ExemptionThatRanOut_IsBlockedAndSaysWhy(ContributionExemptionReason reason, AccessLapseReason expected)
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync(
            [Exemption(reason, Today.AddDays(-366), ContributionAccessGrant.UntilDate, Today.AddDays(-1))]);

        Assert.AreEqual(expected, await CreateService().GetAccessLapseAsync(UserWithRole("User", 5)));
    }

    [TestMethod]
    public async Task IsAccessLapsed_DonationThatOutlastedAnExemption_IsADonationLapse()
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync(
        [
            Exemption(ContributionExemptionReason.Minor, Today.AddDays(-500), ContributionAccessGrant.UntilDate, Today.AddDays(-135)),
            Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(-1)),
        ]);

        Assert.AreEqual(AccessLapseReason.DonationExpired, await CreateService().GetAccessLapseAsync(UserWithRole("User", 5)));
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

        Assert.AreEqual(expected ? AccessLapseReason.DonationExpired : null, await CreateService().GetAccessLapseAsync(user));
    }

    [TestMethod]
    public async Task IsAccessLapsed_UserWithNoContribution_IsNotBlocked()
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync([]);

        Assert.IsNull(await CreateService().GetAccessLapseAsync(UserWithRole("User", 5)));
    }

    [TestMethod]
    public async Task IsAccessLapsed_HostWhoseBeaconIsDisabled_IsNotBlocked()
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync([Hosting(BeaconWith("Ackerville", enabled: false), Today.AddDays(-40))]);

        Assert.IsNull(await CreateService().GetAccessLapseAsync(UserWithRole("User", 5)));
    }

    [TestMethod]
    [DataRow("2026-12-16T05:59:59Z", false, DisplayName = "Winter: 11:59 PM on the last day")]
    [DataRow("2026-12-16T06:00:00Z", true, DisplayName = "Winter: midnight after the last day")]
    [DataRow("2026-07-16T04:59:59Z", false, DisplayName = "Summer: 11:59 PM on the last day")]
    [DataRow("2026-07-16T05:00:00Z", true, DisplayName = "Summer: midnight after the last day")]
    public async Task IsAccessLapsed_AccessLastsUntilMidnightCentralTime(string utcNow, bool expected)
    {
        var now = DateTimeOffset.Parse(utcNow, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;
        var lastDay = new DateTime(2026, now.Month, 15, 0, 0, 0, DateTimeKind.Utc);
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync(
            [Money(25, lastDay.AddYears(-1), ContributionAccessGrant.UntilDate, lastDay)]);

        var lapse = await CreateService(now).GetAccessLapseAsync(UserWithRole("User", 5));

        Assert.AreEqual(expected, lapse.HasValue);
    }

    // ---- Heads-up before access ends ----

    [TestMethod]
    [DataRow(30, true, DisplayName = "Ends in 30 days: warned")]
    [DataRow(0, true, DisplayName = "Ends today: warned")]
    [DataRow(31, false, DisplayName = "Ends in 31 days: not yet")]
    [DataRow(-1, false, DisplayName = "Already lapsed: blocked instead")]
    public async Task GetAccessEnding_WarnsOnlyInTheLastMonth(int daysLeft, bool expected)
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync(
            [Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(daysLeft))]);

        var ending = await CreateService().GetAccessEndingAsync(UserWithRole("User", 5));

        Assert.AreEqual(expected, ending != null);
        if (ending != null)
        {
            Assert.AreEqual(Today.AddDays(daysLeft), ending.EndsOn);
            Assert.AreEqual(AccessLapseReason.DonationExpired, ending.Reason);
        }
    }

    [TestMethod]
    [DataRow(ContributionExemptionReason.Minor, AccessLapseReason.MinorReviewDue)]
    [DataRow(ContributionExemptionReason.Discretionary, AccessLapseReason.ExemptionEnded)]
    public async Task GetAccessEnding_SaysWhatRunsOut(ContributionExemptionReason reason, AccessLapseReason expected)
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync(
            [Exemption(reason, Today.AddDays(-350), ContributionAccessGrant.UntilDate, Today.AddDays(15))]);

        var ending = await CreateService().GetAccessEndingAsync(UserWithRole("User", 5));

        Assert.AreEqual(expected, ending?.Reason);
    }

    [TestMethod]
    [DataRow("Admin")]
    [DataRow("Custodian")]
    public async Task GetAccessEnding_NeverWarnsAdminsOrCustodians(string role)
    {
        _repository.Setup(r => r.GetByUserIdAsync(5)).ReturnsAsync(
            [Money(25, Today.AddDays(-300), ContributionAccessGrant.UntilDate, Today.AddDays(10))]);

        Assert.IsNull(await CreateService().GetAccessEndingAsync(UserWithRole(role, 5)));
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
    [DataRow(ContributionKind.Exemption, null, null, 365, ContributionAccessGrant.UntilDate, "Choose why the user is exempt.")]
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
    [DataRow(ContributionExemptionReason.Minor, ContributionAccessGrant.None, null, "An exemption must give access: choose Until or Lifetime.")]
    [DataRow(ContributionExemptionReason.Discretionary, ContributionAccessGrant.None, null, "An exemption must give access: choose Until or Lifetime.")]
    [DataRow(ContributionExemptionReason.UnableToContribute, ContributionAccessGrant.WhileHosting, null, "An exemption must give access: choose Until or Lifetime.")]
    [DataRow(ContributionExemptionReason.Minor, ContributionAccessGrant.NoExpiration, null, "An under-18 exemption must be reviewed: choose an Until date.")]
    [DataRow(ContributionExemptionReason.Minor, ContributionAccessGrant.UntilDate, 366, "An under-18 exemption must be reviewed within a year of the date granted.")]
    public async Task Create_InvalidExemption_IsRefused(
        ContributionExemptionReason reason, ContributionAccessGrant grant, int? accessUntilDays, string expectedError)
    {
        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.Exemption,
            ReceivedOn = Today,
            ExemptionReason = reason,
            AccessGrant = grant,
            AccessUntil = accessUntilDays.HasValue ? Today.AddDays(accessUntilDays.Value) : null,
        }, Recorder());

        CollectionAssert.Contains(result.Errors.ToList(), expectedError);
        _repository.Verify(r => r.AddAsync(It.IsAny<Contribution>()), Times.Never);
    }

    [TestMethod]
    [DataRow(ContributionExemptionReason.Minor, ContributionAccessGrant.UntilDate, 365)]
    [DataRow(ContributionExemptionReason.Minor, ContributionAccessGrant.UntilDate, 120)]
    [DataRow(ContributionExemptionReason.UnableToContribute, ContributionAccessGrant.NoExpiration, null)]
    [DataRow(ContributionExemptionReason.Discretionary, ContributionAccessGrant.UntilDate, 1000)]
    public async Task Create_ValidExemption_IsSaved(ContributionExemptionReason reason, ContributionAccessGrant grant, int? accessUntilDays)
    {
        Contribution? added = null;
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>()))
            .Callback((Contribution c) => added = c)
            .ReturnsAsync((Contribution c) => c);

        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.Exemption,
            ReceivedOn = Today,
            ExemptionReason = reason,
            AccessGrant = grant,
            AccessUntil = accessUntilDays.HasValue ? Today.AddDays(accessUntilDays.Value) : null,
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.AreEqual(reason, added!.ExemptionReason);
    }

    [TestMethod]
    public async Task Create_MinorExemptionGrantedOnLeapDay_MayLastUntilFeb28()
    {
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>())).ReturnsAsync((Contribution c) => c);

        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.Exemption,
            ReceivedOn = new DateTime(2028, 2, 29),
            ExemptionReason = ContributionExemptionReason.Minor,
            AccessGrant = ContributionAccessGrant.UntilDate,
            AccessUntil = new DateTime(2029, 2, 28),
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
    }

    [TestMethod]
    public async Task Create_Exemption_KeepsNoAmountDescriptionOrBeacon()
    {
        Contribution? added = null;
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>()))
            .Callback((Contribution c) => added = c)
            .ReturnsAsync((Contribution c) => c);

        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.Exemption,
            ReceivedOn = Today,
            Amount = 10,
            PaymentMethod = "PayPal",
            Description = "Born 2011-04-02",
            BeaconID = 3,
            ExemptionReason = ContributionExemptionReason.Discretionary,
            AccessGrant = ContributionAccessGrant.NoExpiration,
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.IsNull(added!.Amount);
        Assert.IsNull(added.PaymentMethod);
        Assert.IsNull(added.Description);
        Assert.IsNull(added.BeaconID);
    }

    [TestMethod]
    public async Task Create_OtherKind_KeepsNoExemptionReason()
    {
        Contribution? added = null;
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>()))
            .Callback((Contribution c) => added = c)
            .ReturnsAsync((Contribution c) => c);

        var result = await CreateService().CreateAsync(new SaveContributionDTO
        {
            UserID = 7,
            Kind = ContributionKind.Money,
            ReceivedOn = Today,
            Amount = 25,
            ExemptionReason = ContributionExemptionReason.Minor,
            AccessGrant = ContributionAccessGrant.None,
        }, Recorder());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.IsNull(added!.ExemptionReason);
    }

    // ---- Who may change contributions ----

    [TestMethod]
    public async Task Create_ByCustodian_ForAnUnlockedUser_IsSaved()
    {
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>())).ReturnsAsync((Contribution c) => c);

        var result = await CreateService().CreateAsync(MoneyInput(), Custodian());

        Assert.AreEqual(0, result.Errors.Count, string.Join(", ", result.Errors));
        Assert.AreEqual(98, result.Contribution!.RecordedByUserID);
    }

    [TestMethod]
    public async Task Create_ByCustodian_ForALockedUser_IsRefused()
    {
        _userRepository.Setup(r => r.GetByIdAsync(8))
            .ReturnsAsync(new User { ID = 8, FirstName = "Lou", LastName = "Locked", Email = "lou@example.com", ContributionsLocked = true, UserRoles = [] });

        var input = MoneyInput();
        input.UserID = 8;
        var result = await CreateService().CreateAsync(input, Custodian());

        Assert.IsTrue(result.Forbidden);
        CollectionAssert.Contains(result.Errors.ToList(), ContributionService.LockedRefusal);
        _repository.Verify(r => r.AddAsync(It.IsAny<Contribution>()), Times.Never);
    }

    [TestMethod]
    public async Task Create_ByAdmin_ForALockedUser_IsSaved()
    {
        _userRepository.Setup(r => r.GetByIdAsync(8))
            .ReturnsAsync(new User { ID = 8, FirstName = "Lou", LastName = "Locked", Email = "lou@example.com", ContributionsLocked = true, UserRoles = [] });
        _repository.Setup(r => r.AddAsync(It.IsAny<Contribution>())).ReturnsAsync((Contribution c) => c);

        var input = MoneyInput();
        input.UserID = 8;
        var result = await CreateService().CreateAsync(input, Recorder());

        Assert.IsFalse(result.Forbidden);
        Assert.IsNotNull(result.Contribution);
    }

    [TestMethod]
    [DataRow(true, false, DisplayName = "Locked user")]
    [DataRow(false, true, DisplayName = "Deleted user")]
    public async Task UpdateAndDelete_ByCustodian_OfALockedOrDeletedUser_AreRefused(bool locked, bool deleted)
    {
        var existing = new Contribution
        {
            ID = 5,
            UserID = deleted ? null : 7,
            User = deleted ? null : new User { ID = 7, FirstName = "Sue", LastName = "Baker", Email = "s@example.com", ContributionsLocked = locked },
            ContributorName = "Sue Baker",
            Kind = ContributionKind.Money,
            ReceivedOn = Today,
            Amount = 10,
        };
        _repository.Setup(r => r.GetByIdAsync(5)).ReturnsAsync(existing);
        var service = CreateService();

        var update = await service.UpdateAsync(5, MoneyInput(), Custodian());
        var delete = await service.DeleteAsync(5, Custodian());

        Assert.IsTrue(update.Forbidden);
        Assert.IsTrue(delete.Forbidden);
        CollectionAssert.Contains(delete.Errors.ToList(), deleted ? ContributionService.DeletedUserRefusal : ContributionService.LockedRefusal);
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Contribution>()), Times.Never);
        _repository.Verify(r => r.DeleteAsync(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public async Task Delete_ByCustodian_OfAnUnlockedUser_Deletes()
    {
        _repository.Setup(r => r.GetByIdAsync(5)).ReturnsAsync(new Contribution
        {
            ID = 5,
            UserID = 7,
            User = new User { ID = 7, FirstName = "Sue", LastName = "Baker", Email = "s@example.com" },
            Kind = ContributionKind.Money,
            ReceivedOn = Today,
        });
        _repository.Setup(r => r.DeleteAsync(5)).ReturnsAsync(true);

        var result = await CreateService().DeleteAsync(5, Custodian());

        Assert.IsNotNull(result.Contribution);
        _repository.Verify(r => r.DeleteAsync(5), Times.Once);
    }

    [TestMethod]
    public async Task Delete_Missing_IsNotFound()
    {
        var result = await CreateService().DeleteAsync(404, Recorder());

        Assert.IsTrue(result.NotFound);
    }

    [TestMethod]
    public void ChangeRefusal_UserWithNeitherRole_IsRefused()
    {
        Assert.AreEqual(ContributionService.NoPermissionRefusal, ContributionService.ChangeRefusal(UserWithRole("Viewer"), new User()));
    }

    private static SaveContributionDTO MoneyInput() => new()
    {
        UserID = 7,
        Kind = ContributionKind.Money,
        ReceivedOn = Today,
        Amount = 20,
        AccessGrant = ContributionAccessGrant.None,
    };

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

    private ContributionService CreateService(DateTime? utcNow = null)
    {
        _userRepository.Setup(r => r.GetByIdAsync(7))
            .ReturnsAsync(new User { ID = 7, FirstName = "Sue", LastName = "Baker", Email = "sue@example.com", UserRoles = [] });
        _beaconRepository.Setup(r => r.GetByIdAsync(3)).ReturnsAsync(BeaconWith("Slinger", enabled: true));

        var time = new Mock<ITimeProvider>();
        time.Setup(t => t.UtcNow).Returns(utcNow ?? Today.AddHours(15));

        return new ContributionService(_repository.Object, _userRepository.Object, _beaconRepository.Object, time.Object);
    }

    private static User Recorder() => new()
    {
        ID = 99,
        FirstName = "Todd",
        LastName = "Admin",
        Email = "admin@example.com",
        UserRoles = [new UserRole { Role = new Role { RoleName = "Admin" }, User = null!, AssignedAt = Today }],
    };

    private static User Custodian() => new()
    {
        ID = 98,
        FirstName = "Carl",
        LastName = "Custodian",
        Email = "custodian@example.com",
        UserRoles = [new UserRole { Role = new Role { RoleName = "Custodian" }, User = null!, AssignedAt = Today }],
    };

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

    private static Contribution Exemption(ContributionExemptionReason reason, DateTime grantedOn, ContributionAccessGrant grant, DateTime? accessUntil = null) => new()
    {
        Kind = ContributionKind.Exemption,
        ExemptionReason = reason,
        ReceivedOn = grantedOn,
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
