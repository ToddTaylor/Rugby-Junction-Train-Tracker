using Microsoft.AspNetCore.Mvc;
using Web.Server.DTOs;
using Web.Server.Middleware;
using Web.Server.Services;

namespace Web.Server.Controllers.v1;

[Route("api/v1/auth")]
[ApiController]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IUserService _userService;
    private readonly IContributionService _contributionService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IAuthService authService, IUserService userService, IContributionService contributionService, ILogger<AuthController> logger)
    {
        _userService = userService;
        _contributionService = contributionService;
        _authService = authService;
        _logger = logger;
    }

    /// <summary>
    /// Tells the web client whether its sign-in token is still good. AuthTokenMiddleware answers 401 before this
    /// runs when the token is invalid, expired or belongs to an inactive user, which signs the client out.
    /// accessEnding is set when the user's access ends within ContributionService.DueSoonDays days, so the map can
    /// warn them.
    /// </summary>
    [HttpGet("session")]
    public async Task<IActionResult> GetSession()
    {
        if (HttpContext.Items["UserId"] is not int)
        {
            return Ok(new { authenticated = false, accessEnding = (AccessEndingDTO?)null });
        }

        var user = await HttpContext.GetSignedInUserAsync(_userService);
        var accessEnding = user == null ? null : await _contributionService.GetAccessEndingAsync(user);
        return Ok(new { authenticated = true, accessEnding });
    }

    /// <summary>
    /// Logs out the user by invalidating the token.
    /// </summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] string token)
    {
        try
        {
            var success = await _authService.InvalidateTokenAsync(token);
            if (success)
            {
                return Ok(new { success = true });
            }
            return BadRequest(new { success = false, errors = new List<string> { "Invalid token or already logged out." } });
        }
        catch (Exception ex)
        {
            // The token is a credential, so it is kept out of the log.
            _logger.LogError(ex, "An error occurred while logging out.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, errors = new List<string> { "An error occurred while logging out." } });
        }
    }

    /// <summary>
    /// Sends a verification code to the provided email address. The answer is the same whether or not the
    /// address has an account, so it cannot be used to find out who is registered, with one exception: for a
    /// user whose access has lapsed it says so (accessLapsed, and why in accessLapseReason), so the sign-in page can
    /// explain what to do.
    /// </summary>
    [HttpPost("send-code")]
    public async Task<IActionResult> SendCode([FromBody] SendCodeRequestDTO request)
    {
        try
        {
            var result = await _authService.SendCodeAsync(request.Email);
            if (result.Success)
            {
                return Ok(new { success = true, accessLapsed = result.AccessLapsed, accessLapseReason = result.LapseReason });
            }
            return BadRequest(new { success = false, errors = result.Errors });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while sending verification code to {Email}", request.Email);
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, errors = new List<string> { "An error occurred while sending the verification code." } });
        }
    }

    /// <summary>
    /// Verifies a previously sent code and returns an auth token.
    /// </summary>
    [HttpPost("verify-code")]
    public async Task<IActionResult> VerifyCode([FromBody] VerifyCodeRequestDTO request)
    {
        try
        {
            var (success, result, errors) = await _authService.VerifyCodeAsync(request.Email, request.Code, request.Remember);
            if (success && result != null)
            {
                return Ok(new { success, token = result.Token, expiresUtc = result.ExpiresUtc, roles = result.Roles, userId = result.UserId });
            }
            var lapse = AuthService.LapseReasonIn(errors);
            return BadRequest(new { success, errors, accessLapsed = lapse.HasValue, accessLapseReason = lapse });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while verifying code for {Email}", request.Email);
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, errors = new List<string> { "An error occurred while verifying the code." } });
        }
    }
}
