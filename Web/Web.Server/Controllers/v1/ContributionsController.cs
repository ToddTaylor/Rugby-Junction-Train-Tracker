using MapsterMapper;
using Microsoft.AspNetCore.Mvc;
using Web.Server.DTOs;
using Web.Server.Enums;
using Web.Server.Filters;
using Web.Server.Services;

namespace Web.Server.Controllers.v1
{
    /// <summary>
    /// What users give to keep the train tracker running. Admins and Custodians may see, record, change and delete
    /// contributions, except that a Custodian may not change those of a user an Admin has locked, or of a deleted
    /// user (403). The rules are in ContributionService.
    /// </summary>
    [Route("api/v1/[controller]")]
    [ApiController]
    public class ContributionsController : ControllerBase
    {
        private readonly IContributionService _contributionService;
        private readonly IMapper _mapper;
        private readonly ILogger<ContributionsController> _logger;

        public ContributionsController(IContributionService contributionService, IMapper mapper, ILogger<ContributionsController> logger)
        {
            _contributionService = contributionService;
            _mapper = mapper;
            _logger = logger;
        }

        // GET: api/v1/Contributions, or api/v1/Contributions?userId=5 for one user's
        [HttpGet]
        [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
        public async Task<ActionResult> GetContributions([FromQuery] int? userId)
        {
            var contributions = userId.HasValue
                ? await _contributionService.GetByUserIdAsync(userId.Value)
                : await _contributionService.GetAllAsync();

            return Ok(new MessageEnvelope<List<ContributionDTO>>(_mapper.Map<List<ContributionDTO>>(contributions), []));
        }

        // GET: api/v1/Contributions/5
        [HttpGet("{id}")]
        [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
        public async Task<ActionResult> GetContribution(int id)
        {
            var contribution = await _contributionService.GetByIdAsync(id);
            if (contribution == null)
            {
                return NotFound(new MessageEnvelope<ContributionDTO?>(null, ["Contribution not found."]));
            }

            return Ok(new MessageEnvelope<ContributionDTO>(_mapper.Map<ContributionDTO>(contribution), []));
        }

        // POST: api/v1/Contributions
        [HttpPost]
        [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
        public async Task<ActionResult> PostContribution(SaveContributionDTO input)
        {
            var actor = RequireRoleAttribute.GetCurrentUser(HttpContext);
            if (actor == null)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new MessageEnvelope<ContributionDTO?>(null, ["You do not have permission to do this."]));
            }

            var result = await _contributionService.CreateAsync(input, actor);
            if (result.Forbidden)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new MessageEnvelope<ContributionDTO?>(null, [.. result.Errors]));
            }

            if (result.Contribution == null)
            {
                return BadRequest(new MessageEnvelope<ContributionDTO?>(null, [.. result.Errors]));
            }

            _logger.LogInformation("User {ActorId} recorded contribution {ContributionId} for user {UserId}.", actor.ID, result.Contribution.ID, input.UserID);
            var dto = _mapper.Map<ContributionDTO>(result.Contribution);
            return CreatedAtAction(nameof(GetContribution), new { id = dto.ID }, new MessageEnvelope<ContributionDTO>(dto, []));
        }

        // PUT: api/v1/Contributions/5
        [HttpPut("{id}")]
        [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
        public async Task<ActionResult> PutContribution(int id, SaveContributionDTO input)
        {
            var actor = RequireRoleAttribute.GetCurrentUser(HttpContext);
            if (actor == null)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new MessageEnvelope<ContributionDTO?>(null, ["You do not have permission to do this."]));
            }

            var result = await _contributionService.UpdateAsync(id, input, actor);
            if (result.NotFound)
            {
                return NotFound(new MessageEnvelope<ContributionDTO?>(null, [.. result.Errors]));
            }

            if (result.Forbidden)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new MessageEnvelope<ContributionDTO?>(null, [.. result.Errors]));
            }

            if (result.Contribution == null)
            {
                return BadRequest(new MessageEnvelope<ContributionDTO?>(null, [.. result.Errors]));
            }

            _logger.LogInformation("User {ActorId} changed contribution {ContributionId}.", actor.ID, id);
            return Ok(new MessageEnvelope<ContributionDTO>(_mapper.Map<ContributionDTO>(result.Contribution), []));
        }

        // DELETE: api/v1/Contributions/5
        [HttpDelete("{id}")]
        [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
        public async Task<IActionResult> DeleteContribution(int id)
        {
            var actor = RequireRoleAttribute.GetCurrentUser(HttpContext);
            if (actor == null)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new MessageEnvelope<ContributionDTO?>(null, ["You do not have permission to do this."]));
            }

            var result = await _contributionService.DeleteAsync(id, actor);
            if (result.NotFound)
            {
                return NotFound(new MessageEnvelope<ContributionDTO?>(null, [.. result.Errors]));
            }

            if (result.Forbidden)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new MessageEnvelope<ContributionDTO?>(null, [.. result.Errors]));
            }

            _logger.LogInformation("User {ActorId} deleted contribution {ContributionId}.", actor.ID, id);
            return NoContent();
        }
    }
}
