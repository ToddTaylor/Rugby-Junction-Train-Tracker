using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text.Json;
using Web.Server.Controllers.v1;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Services;

namespace Web.ServerTests.Controllers;

[TestClass]
public class AuthControllerSessionTests
{
    private readonly Mock<IUserService> _userService = new();
    private readonly Mock<IContributionService> _contributionService = new();

    [TestMethod]
    public async Task GetSession_AccessEndingSoon_TellsTheUserWhenAndWhy()
    {
        var user = new User { ID = 7, IsActive = true, UserRoles = [] };
        _userService.Setup(s => s.GetUserByIdAsync(7)).ReturnsAsync(user);
        _contributionService.Setup(s => s.GetAccessEndingAsync(user)).ReturnsAsync(new AccessEndingDTO
        {
            EndsOn = new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc),
            Reason = AccessLapseReason.MinorReviewDue,
        });

        var json = await SessionJsonAsync(userId: 7);

        StringAssert.Contains(json, "\"authenticated\":true");
        StringAssert.Contains(json, "\"reason\":\"MinorReviewDue\"");
        StringAssert.Contains(json, "\"endsOn\":\"2027-01-10T00:00:00Z\"");
    }

    [TestMethod]
    public async Task GetSession_AccessNotEndingSoon_SendsNoWarning()
    {
        var user = new User { ID = 7, IsActive = true, UserRoles = [] };
        _userService.Setup(s => s.GetUserByIdAsync(7)).ReturnsAsync(user);

        var json = await SessionJsonAsync(userId: 7);

        StringAssert.Contains(json, "\"accessEnding\":null");
    }

    private async Task<string> SessionJsonAsync(int? userId)
    {
        var controller = new AuthController(Mock.Of<IAuthService>(), _userService.Object, _contributionService.Object, NullLogger<AuthController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        if (userId.HasValue)
        {
            controller.HttpContext.Items["UserId"] = userId.Value;
        }

        var result = (OkObjectResult)await controller.GetSession();
        return JsonSerializer.Serialize(result.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}
