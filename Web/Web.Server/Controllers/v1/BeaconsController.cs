using MapsterMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Web.Server.DTOs;
using Web.Server.Enums;
using Web.Server.Filters;
using Web.Server.Entities;
using Web.Server.Services;

namespace Web.Server.Controllers.v1
{
    [Route("api/v1/[controller]")]
    [ApiController]
    public class BeaconsController : ControllerBase
    {
        private readonly IBeaconService _beaconService;
        /// <summary>
        /// Header a beacon PC sends its device key in.
        /// </summary>
        public const string DeviceKeyHeaderName = "X-Beacon-Key";

        private readonly IServerHealthService _serverHealthService;
        private readonly IServerCommandService _serverCommandService;
        private readonly IUserService _userService;
        private readonly ILogger<BeaconsController> _logger;
        private readonly IMapper _mapper;

        public BeaconsController(
            IBeaconService beaconService,
            IServerHealthService serverHealthService,
            IServerCommandService serverCommandService,
            IUserService userService,
            ILogger<BeaconsController> logger,
            IMapper mapper)
        {
            _beaconService = beaconService;
            _serverHealthService = serverHealthService;
            _serverCommandService = serverCommandService;
            _userService = userService;
            _logger = logger;
            _mapper = mapper;
        }

        // GET: api/v1/Beacons
        [HttpGet]
        public async Task<ActionResult> GetBeacons()
        {
            var response = new MessageEnvelope<IEnumerable<BeaconDTO>>(null, []);
            try
            {
                var beacons = (await _beaconService.GetBeaconsAsync()).ToList();
                var currentUser = await GetCurrentUserAsync();
                response.Data = beacons.Select(b => ToDto(b, currentUser)).ToList();
                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching beacons.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // GET: api/v1/Beacons/5
        [HttpGet("{id}")]
        public async Task<ActionResult<BeaconDTO>> GetBeacon(int id)
        {
            var response = new MessageEnvelope<RailroadDTO>(null, []);
            try
            {
                var beacon = await _beaconService.GetBeaconByIdAsync(id);

                if (beacon == null)
                {
                    return NotFound();
                }

                var beaconDTO = ToDto(beacon, await GetCurrentUserAsync());

                return Ok(beaconDTO);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the beacon.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // PUT: api/v1/Beacons/5
        [RequireRole(RoleNames.Admin)]
        [HttpPut("{id}")]
        public async Task<IActionResult> PutBeacon(int id, UpdateBeaconDTO updateBeaconDTO)
        {
            var response = new MessageEnvelope<BeaconDTO>(null, []);
            try
            {
                if (id != updateBeaconDTO.ID)
                {
                    return BadRequest();
                }

                if (!BeaconRemoteViewUrl.TryNormalize(updateBeaconDTO.RemoteViewUrl, out var remoteViewUrl, out var urlError))
                {
                    response.Errors.Add(urlError!);
                    return BadRequest(response);
                }
                updateBeaconDTO.RemoteViewUrl = remoteViewUrl;

                if (!BeaconState.TryNormalize(updateBeaconDTO.State, out var state, out var stateError))
                {
                    response.Errors.Add(stateError!);
                    return BadRequest(response);
                }
                updateBeaconDTO.State = state;

                var beacon = _mapper.Map<Beacon>(updateBeaconDTO);

                Beacon updatedBeacon;
                try
                {
                    updatedBeacon = await _beaconService.UpdateBeaconAsync(id, beacon);
                }
                catch (KeyNotFoundException)
                {
                    return NotFound();
                }

                response.Data = _mapper.Map<BeaconDTO>(updatedBeacon);
                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while updating the beacon.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // POST: api/v1/Beacons
        [RequireRole(RoleNames.Admin)]
        [HttpPost]
        public async Task<ActionResult> PostBeacon(CreateBeaconDTO createBeaconDTO)
        {
            var response = new MessageEnvelope<BeaconDTO>(null, []);
            try
            {
                if (!BeaconRemoteViewUrl.TryNormalize(createBeaconDTO.RemoteViewUrl, out var remoteViewUrl, out var urlError))
                {
                    response.Errors.Add(urlError!);
                    return BadRequest(response);
                }
                createBeaconDTO.RemoteViewUrl = remoteViewUrl;

                if (!BeaconState.TryNormalize(createBeaconDTO.State, out var state, out var stateError))
                {
                    response.Errors.Add(stateError!);
                    return BadRequest(response);
                }
                createBeaconDTO.State = state;

                var beacon = _mapper.Map<Beacon>(createBeaconDTO);
                var createdBeacon = await _beaconService.CreateBeaconAsync(beacon);
                response.Data = _mapper.Map<BeaconDTO>(createdBeacon);
                return CreatedAtAction("GetBeacon", new { id = response.Data.ID }, response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while creating the beacon.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // POST: api/v1/Beacons/Health/{id}
        /// <summary>
        /// Beacon PC health check. Current ConsoleApp versions send a diagnostics report in the body;
        /// older versions send an empty body, which only records the check-in.
        /// Once the beacon has a device key, the PC must send it in X-Beacon-Key or the check-in is refused (401).
        /// With a valid key, the response is 200 { command } when a reboot or restart-apps command is waiting, else 204.
        /// </summary>
        [HttpPost("Health/{id}")]
        public async Task<IActionResult> CheckHealth(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BeaconDiagnosticsReportDTO? report = null)
        {
            try
            {
                if (id == 0)
                {
                    return BadRequest("A beacon ID is required.");
                }

                var beacon = await _beaconService.GetBeaconByIdAsync(id);

                if (beacon == null)
                {
                    return NotFound();
                }

                var keyCheck = await _serverCommandService.CheckDeviceKeyAsync(id, Request.Headers[DeviceKeyHeaderName].FirstOrDefault());
                if (keyCheck == DeviceKeyCheck.Invalid)
                {
                    _logger.LogWarning("Health check for beacon {BeaconId} refused: missing or wrong device key.", id);
                    return Unauthorized(new { error = "Missing or wrong device key." });
                }

                await _beaconService.UpdateBeaconHealthAsync(id, beacon);

                BeaconDiagnostics? diagnostics = null;
                if (report != null)
                {
                    diagnostics = _mapper.Map<BeaconDiagnostics>(report);
                    await _serverHealthService.RecordDiagnosticsAsync(id, diagnostics);
                }

                if (keyCheck == DeviceKeyCheck.Valid)
                {
                    var command = await _serverCommandService.HandleCheckInAsync(id, diagnostics);
                    if (command != null)
                    {
                        return Ok(new BeaconHealthResponseDTO { Command = command });
                    }
                }

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while checking health for beacon {BeaconId}.", id);
                return StatusCode(StatusCodes.Status500InternalServerError, new { error = ex.Message });
            }
        }

        // POST: api/v1/Beacons/Health/{id}/commands/{commandId}
        /// <summary>
        /// The beacon PC reports on a command it received: Started before carrying it out, then Succeeded or Failed,
        /// or Rejected when it refuses. Requires the beacon's device key. A 409 on Started tells the PC not to run it.
        /// </summary>
        [HttpPost("Health/{id}/commands/{commandId:int}")]
        public async Task<IActionResult> ReportCommand(int id, int commandId, BeaconCommandReportDTO report)
        {
            try
            {
                var keyCheck = await _serverCommandService.CheckDeviceKeyAsync(id, Request.Headers[DeviceKeyHeaderName].FirstOrDefault());
                if (keyCheck != DeviceKeyCheck.Valid)
                {
                    _logger.LogWarning("Command report for beacon {BeaconId} refused: missing or wrong device key.", id);
                    return Unauthorized(new { error = "Missing or wrong device key." });
                }

                return await _serverCommandService.ReportCommandAsync(id, commandId, report) switch
                {
                    CommandChangeResult.Updated => NoContent(),
                    CommandChangeResult.NotFound => NotFound(),
                    _ => Conflict(new { error = "The command was cancelled, expired or already handled." }),
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while recording a command report for beacon {BeaconId}.", id);
                return StatusCode(StatusCodes.Status500InternalServerError, new { error = ex.Message });
            }
        }

        // DELETE: api/v1/Beacons/5
        [RequireRole(RoleNames.Admin)]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteBeacon(int id)
        {
            try
            {
                var success = await _beaconService.DeleteBeaconAsync(id);
                if (!success)
                {
                    return NotFound();
                }

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while deleting beacon {BeaconId}.", id);
                return StatusCode(StatusCodes.Status500InternalServerError, new { error = ex.Message });
            }
        }

        /// <summary>
        /// Maps a beacon for a read endpoint, which anyone with the public API key may call, so the remote view URL is
        /// left out unless the signed-in user may see it.
        /// </summary>
        private BeaconDTO ToDto(Beacon beacon, User? currentUser)
        {
            var dto = _mapper.Map<BeaconDTO>(beacon);
            if (!BeaconRemoteViewUrl.CanView(currentUser, beacon))
            {
                dto.RemoteViewUrl = null;
            }

            return dto;
        }

        private async Task<User?> GetCurrentUserAsync()
        {
            if (!HttpContext.Items.TryGetValue("UserId", out var userIdObj) || userIdObj is not int userId)
            {
                return null;
            }

            return await _userService.GetUserByIdAsync(userId);
        }
    }
}

