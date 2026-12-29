using Web.Server.DTOs;
using Web.Server.Entities;

namespace Web.Server.Services;

public interface IAuthService
{
    Task<SendCodeResult> SendCodeAsync(string email);
    Task<(bool Success, AuthVerifySuccessDTO? Result, List<string> Errors)> VerifyCodeAsync(string email, string code, bool remember);
    /// <summary>
    /// The active user the token belongs to, with roles loaded, or null when the token is unknown, has expired, or
    /// belongs to an inactive or deleted user.
    /// </summary>
    Task<User?> ValidateAndRefreshTokenAsync(string token);
    Task<bool> InvalidateTokenAsync(string token);
}
