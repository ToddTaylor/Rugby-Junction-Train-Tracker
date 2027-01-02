using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Web.Server.Controllers.v1;
using Web.Server.Data;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services;

namespace Web.ServerTests.Services;

/// <summary>
/// Runs on SQLite with the real migrations, because the railroad list is stored in one column.
/// </summary>
[TestClass]
public class UserSettingsServiceTests
{
    private SqliteConnection _connection = null!;
    private int _ann;
    private int _bob;

    [TestInitialize]
    public async Task Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        var ann = new User { FirstName = "Ann", LastName = "A", Email = "ann@example.com", IsActive = true };
        var bob = new User { FirstName = "Bob", LastName = "B", Email = "bob@example.com", IsActive = true };
        context.Users.AddRange(ann, bob);
        await context.SaveChangesAsync();
        (_ann, _bob) = (ann.ID, bob.ID);
    }

    [TestCleanup]
    public void Cleanup() => _connection.Dispose();

    private TelemetryDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<TelemetryDbContext>().UseSqlite(_connection).Options);

    /// <summary>A new context each time, as every request has its own.</summary>
    private async Task<T> WithServiceAsync<T>(Func<UserSettingsService, Task<T>> action)
    {
        await using var context = CreateContext();
        var time = new Mock<ITimeProvider>();
        time.Setup(t => t.UtcNow).Returns(new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc));
        return await action(new UserSettingsService(new UserSettingsRepository(context), time.Object));
    }

    private Task<UserSettingsDTO> GetAsync(int userId) => WithServiceAsync(s => s.GetAsync(userId));
    private Task<UserSettingsDTO> UpdateAsync(int userId, UserSettingsDTO changes) => WithServiceAsync(s => s.UpdateAsync(userId, changes));

    [TestMethod]
    public async Task GetAsync_ReturnsNulls_WhenTheUserNeverChoseASetting()
    {
        var settings = await GetAsync(_ann);

        Assert.IsNull(settings.TrainsBetweenBeaconsVisible);
        Assert.IsNull(settings.TrainsBetweenBeaconsColor);
        Assert.IsNull(settings.SelectedRailroads);
        Assert.IsNull(settings.MapTheme);
    }

    [TestMethod]
    public async Task UpdateAsync_SavesEverySetting()
    {
        await UpdateAsync(_ann, new UserSettingsDTO
        {
            TrainsBetweenBeaconsVisible = false,
            TrainsBetweenBeaconsColor = "violet",
            MilepostsVisible = false,
            DefectDetectorsVisible = true,
            SelectedRailroads = ["CN", "UP"],
            MapTheme = "light",
            HourFormat = "12",
        });

        var settings = await GetAsync(_ann);
        Assert.AreEqual(false, settings.TrainsBetweenBeaconsVisible);
        Assert.AreEqual("violet", settings.TrainsBetweenBeaconsColor);
        Assert.AreEqual(false, settings.MilepostsVisible);
        Assert.AreEqual(true, settings.DefectDetectorsVisible);
        CollectionAssert.AreEqual(new[] { "CN", "UP" }, settings.SelectedRailroads);
        Assert.AreEqual("light", settings.MapTheme);
        Assert.AreEqual("12", settings.HourFormat);
    }

    [TestMethod]
    public async Task UpdateAsync_LeavesTheSettingsThatWereNotSent()
    {
        await UpdateAsync(_ann, new UserSettingsDTO { MapTheme = "light", SelectedRailroads = ["CN"] });

        var returned = await UpdateAsync(_ann, new UserSettingsDTO { TrainsBetweenBeaconsColor = "teal" });

        Assert.AreEqual("light", returned.MapTheme);
        var settings = await GetAsync(_ann);
        Assert.AreEqual("light", settings.MapTheme);
        Assert.AreEqual("teal", settings.TrainsBetweenBeaconsColor);
        CollectionAssert.AreEqual(new[] { "CN" }, settings.SelectedRailroads);
    }

    [TestMethod]
    public async Task UpdateAsync_KeepsAnEmptyRailroadList_ApartFromNeverChosen()
    {
        await UpdateAsync(_ann, new UserSettingsDTO { SelectedRailroads = [] });

        Assert.AreEqual(0, (await GetAsync(_ann)).SelectedRailroads!.Count);
    }

    [TestMethod]
    public async Task UpdateAsync_DoesNotChangeAnotherUsersSettings()
    {
        await UpdateAsync(_ann, new UserSettingsDTO { MapTheme = "light" });
        await UpdateAsync(_bob, new UserSettingsDTO { MapTheme = "dark" });

        Assert.AreEqual("light", (await GetAsync(_ann)).MapTheme);
        Assert.AreEqual("dark", (await GetAsync(_bob)).MapTheme);
    }

    [TestMethod]
    public async Task DeletingAUser_DeletesTheirSettings()
    {
        await UpdateAsync(_ann, new UserSettingsDTO { MapTheme = "light" });
        await using var context = CreateContext();

        await context.Users.Where(u => u.ID == _ann).ExecuteDeleteAsync();

        Assert.AreEqual(0, await context.UserSettings.CountAsync());
    }

    [TestMethod]
    [DataRow("amber", true)]
    [DataRow(null, true)]
    [DataRow("#ffb52e", false)]
    [DataRow("red", false)]
    public void Validation_AcceptsOnlyTheOfferedColors(string? color, bool valid) =>
        Assert.AreEqual(valid, IsValid(new UserSettingsDTO { TrainsBetweenBeaconsColor = color }));

    [TestMethod]
    public void Validation_RefusesUnknownValuesAndLongRailroadCodes()
    {
        Assert.IsFalse(IsValid(new UserSettingsDTO { MapTheme = "blue" }));
        Assert.IsFalse(IsValid(new UserSettingsDTO { HourFormat = "13" }));
        Assert.IsFalse(IsValid(new UserSettingsDTO { SelectedRailroads = [new string('X', 21)] }));
        Assert.IsFalse(IsValid(new UserSettingsDTO { SelectedRailroads = Enumerable.Repeat("CN", 101).ToList() }));
        Assert.IsTrue(IsValid(new UserSettingsDTO { MapTheme = "dark", HourFormat = "24", SelectedRailroads = ["UNKNOWN"] }));
    }

    private static bool IsValid(UserSettingsDTO dto) => Validator.TryValidateObject(dto, new ValidationContext(dto), null, validateAllProperties: true);

    [TestMethod]
    public async Task Controller_RefusesRequestsWithoutAUser_AndUsesTheSignedInOne()
    {
        var service = new Mock<IUserSettingsService>(MockBehavior.Strict);
        var controller = new UserSettingsController(service.Object) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        Assert.IsInstanceOfType<UnauthorizedObjectResult>((await controller.GetSettings()).Result);
        Assert.IsInstanceOfType<UnauthorizedObjectResult>((await controller.UpdateSettings(new())).Result);

        controller.HttpContext.Items["UserId"] = 7;
        service.Setup(s => s.GetAsync(7)).ReturnsAsync(new UserSettingsDTO { MapTheme = "light" });
        var ok = (OkObjectResult)(await controller.GetSettings()).Result!;
        Assert.AreEqual("light", ((MessageEnvelope<UserSettingsDTO>)ok.Value!).Data.MapTheme);
    }
}
