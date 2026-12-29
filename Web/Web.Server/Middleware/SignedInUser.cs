using Web.Server.Entities;
using Web.Server.Services;

namespace Web.Server.Middleware;

/// <summary>
/// Gives filters and controllers the user AuthTokenMiddleware already loaded, so a request reads them only once.
/// </summary>
public static class SignedInUser
{
    /// <summary>
    /// HttpContext.Items key for the signed-in user, with roles loaded.
    /// </summary>
    public const string ItemKey = "SignedInUser";

    /// <summary>
    /// The signed-in user, or null when nobody is signed in or the user no longer exists.
    /// </summary>
    public static async Task<User?> GetSignedInUserAsync(this HttpContext context, IUserService userService)
    {
        if (!context.Items.TryGetValue("UserId", out var userIdObj) || userIdObj is not int userId)
        {
            return null;
        }

        return context.Items.TryGetValue(ItemKey, out var value) && value is User user
            ? user
            : await userService.GetUserByIdAsync(userId);
    }
}
