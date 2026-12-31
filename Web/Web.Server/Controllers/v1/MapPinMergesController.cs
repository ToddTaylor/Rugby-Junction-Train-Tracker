using Microsoft.AspNetCore.Mvc;
using Web.Server.DTOs;
using Web.Server.Enums;
using Web.Server.Filters;
using Web.Server.Services;

namespace Web.Server.Controllers.v1
{
    /// <summary>
    /// The log of merged map pins, and the switch for merging pins that move together.
    /// </summary>
    [Route("api/v1/[controller]")]
    [ApiController]
    public class MapPinMergesController : ControllerBase
    {
        private readonly IMapPinMergeService _mapPinMergeService;
        private readonly ILogger<MapPinMergesController> _logger;

        public MapPinMergesController(IMapPinMergeService mapPinMergeService, ILogger<MapPinMergesController> logger)
        {
            _mapPinMergeService = mapPinMergeService;
            _logger = logger;
        }

        [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
        [HttpGet]
        public Task<ActionResult<MessageEnvelope<MapPinMergePageDTO>>> GetMerges([FromQuery] int page = 0, [FromQuery] int pageSize = 25) =>
            RespondAsync(() => _mapPinMergeService.GetPageAsync(page, pageSize), "fetching map pin merges");

        [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
        [HttpGet("settings")]
        public Task<ActionResult<MessageEnvelope<MapPinMergeSettingsDTO>>> GetSettings() =>
            RespondAsync(_mapPinMergeService.GetSettingsAsync, "fetching map pin merge settings");

        [RequireRole(RoleNames.Admin)]
        [HttpPut("settings")]
        public Task<ActionResult<MessageEnvelope<MapPinMergeSettingsDTO>>> UpdateSettings(UpdateMapPinMergeSettingsDTO request) =>
            RespondAsync(() => _mapPinMergeService.UpdateSettingsAsync(request.MovementMergeEnabled!.Value), "updating map pin merge settings");

        private async Task<ActionResult<MessageEnvelope<T>>> RespondAsync<T>(Func<Task<T>> action, string description)
        {
            var response = new MessageEnvelope<T>(default!, []);
            try
            {
                response.Data = await action();
                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while {Description}.", description);
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }
    }
}
