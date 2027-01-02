using Microsoft.AspNetCore.Mvc;
using Web.Server.DTOs;
using Web.Server.Services;

namespace Web.Server.Controllers.v1
{
    /// <summary>
    /// The signed-in user's own map settings, which follow the user from device to device.
    /// </summary>
    [Route("api/v1/[controller]")]
    [ApiController]
    public class UserSettingsController : ControllerBase
    {
        private readonly IUserSettingsService _userSettingsService;

        public UserSettingsController(IUserSettingsService userSettingsService)
        {
            _userSettingsService = userSettingsService;
        }

        [HttpGet]
        public async Task<ActionResult<MessageEnvelope<UserSettingsDTO>>> GetSettings()
        {
            return HttpContext.Items["UserId"] is int userId
                ? Ok(new MessageEnvelope<UserSettingsDTO>(await _userSettingsService.GetAsync(userId), []))
                : NotSignedIn();
        }

        /// <summary>
        /// Saves the settings that are not null and leaves the others as they are.
        /// </summary>
        [HttpPatch]
        public async Task<ActionResult<MessageEnvelope<UserSettingsDTO>>> UpdateSettings([FromBody] UserSettingsDTO changes)
        {
            return HttpContext.Items["UserId"] is int userId
                ? Ok(new MessageEnvelope<UserSettingsDTO>(await _userSettingsService.UpdateAsync(userId, changes), []))
                : NotSignedIn();
        }

        private UnauthorizedObjectResult NotSignedIn() =>
            Unauthorized(new MessageEnvelope<UserSettingsDTO>(null!, ["User not authenticated."]));
    }
}
