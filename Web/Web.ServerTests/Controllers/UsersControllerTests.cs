using MapsterMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging;
using Moq;
using Web.Server.Controllers.v1;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Services;

namespace Web.ServerTests.Controllers;

/// <summary>
/// RequireRole lets only Admins reach the actions that change users; EndpointAuthorizationTests checks that.
/// </summary>
[TestClass]
public class UsersControllerTests
{
    private const int TargetId = 20;

    private readonly Mock<IUserService> _userService = new();
    private readonly Mock<IContributionService> _contributionService = new();

    [TestMethod]
    public async Task Create_CreatesUser()
    {
        var controller = CreateController();

        var result = await controller.PostUser(NewUser("Admin"));

        AssertStatus(StatusCodes.Status201Created, result);
        _userService.Verify(s => s.CreateUserAsync(It.IsAny<User>()), Times.Once);
    }

    [TestMethod]
    public async Task Update_UpdatesUser()
    {
        var controller = CreateController(targetRole: "Custodian");

        var result = await controller.PutUser(TargetId, ExistingUser("Admin"));

        AssertStatus(StatusCodes.Status200OK, result);
        _userService.Verify(s => s.UpdateUserAsync(TargetId, It.IsAny<User>()), Times.Once);
    }

    [TestMethod]
    public async Task Update_NewEmailAddress_UpdatesUser()
    {
        var controller = CreateController(targetRole: "Custodian");
        var update = ExistingUser("Custodian");
        update.Email = "changed@example.com";

        var result = await controller.PutUser(TargetId, update);

        AssertStatus(StatusCodes.Status200OK, result);
        _userService.Verify(s => s.UpdateUserAsync(TargetId, It.IsAny<User>()), Times.Once);
    }

    [TestMethod]
    public async Task Update_EmailOfAnotherUser_IsRefused()
    {
        var controller = CreateController(targetRole: "Custodian");
        _userService.Setup(s => s.GetUserByEmailAsync("taken@example.com")).ReturnsAsync(UserWith(TargetId + 1, "Viewer"));
        var update = ExistingUser("Custodian");
        update.Email = "taken@example.com";

        var result = await controller.PutUser(TargetId, update);

        AssertStatus(StatusCodes.Status400BadRequest, result);
        _userService.Verify(s => s.UpdateUserAsync(It.IsAny<int>(), It.IsAny<User>()), Times.Never);
    }

    [TestMethod]
    public async Task Update_UnknownUser_IsNotFound()
    {
        var controller = CreateController(targetRole: null);

        var result = await controller.PutUser(TargetId, ExistingUser());

        AssertStatus(StatusCodes.Status404NotFound, result);
    }

    [TestMethod]
    public async Task Delete_DeletesUser()
    {
        var controller = CreateController(targetRole: "Admin");

        var result = await controller.DeleteUser(TargetId);

        AssertStatus(StatusCodes.Status204NoContent, result);
        _userService.Verify(s => s.DeleteUserAsync(TargetId), Times.Once);
    }

    [TestMethod]
    public async Task Delete_UnknownUser_IsNotFound()
    {
        var controller = CreateController(targetRole: null);

        var result = await controller.DeleteUser(TargetId + 1);

        AssertStatus(StatusCodes.Status404NotFound, result);
    }

    private static void AssertStatus(int expected, object result)
    {
        var statusResult = result as IStatusCodeActionResult;
        Assert.IsNotNull(statusResult);
        Assert.AreEqual(expected, statusResult.StatusCode);
    }

    private static CreateUserDTO NewUser(params string[] roles) => new()
    {
        FirstName = "New",
        LastName = "User",
        Email = "new@example.com",
        IsActive = true,
        Roles = [.. roles],
    };

    private static UpdateUserDTO ExistingUser(params string[] roles) => new()
    {
        ID = TargetId,
        FirstName = "Existing",
        LastName = "User",
        Email = "existing@example.com",
        IsActive = true,
        Roles = [.. roles],
    };

    private static User UserWith(int id, string? roleName) => new()
    {
        ID = id,
        Email = "existing@example.com",
        IsActive = true,
        UserRoles = roleName == null
            ? []
            : [new UserRole { Role = new Role { RoleName = roleName }, User = null!, AssignedAt = DateTime.UtcNow }],
    };

    /// <param name="targetRole">Role of the stored user with <see cref="TargetId"/>, or null when there is none.</param>
    private UsersController CreateController(string? targetRole = null)
    {
        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<User>(It.IsAny<object>())).Returns(() => new User { Email = "new@example.com" });
        mapper.Setup(m => m.Map<UserDTO>(It.IsAny<object>())).Returns(() => new UserDTO
        {
            ID = TargetId,
            FirstName = "Any",
            LastName = "User",
            Email = "any@example.com",
            Roles = [],
        });

        if (targetRole != null)
        {
            var target = UserWith(TargetId, targetRole);
            _userService.Setup(s => s.GetUserByIdAsync(TargetId)).ReturnsAsync(target);
            _userService.Setup(s => s.GetUserByEmailAsync("existing@example.com")).ReturnsAsync(target);
        }

        _userService.Setup(s => s.GetRoleByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => new Role { RoleId = 1, RoleName = name });
        _userService.Setup(s => s.CreateUserAsync(It.IsAny<User>())).ReturnsAsync((User user) => user);
        _userService.Setup(s => s.UpdateUserAsync(TargetId, It.IsAny<User>())).ReturnsAsync((int _, User user) => user);
        _userService.Setup(s => s.DeleteUserAsync(TargetId)).ReturnsAsync(true);

        var httpContext = new DefaultHttpContext();
        _contributionService.Setup(s => s.GetSummaryAsync(It.IsAny<User>())).ReturnsAsync(new ContributionSummaryDTO());

        return new UsersController(new Mock<ILogger<UsersController>>().Object, mapper.Object, _userService.Object, _contributionService.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
    }
}
