using MapsterMapper;
using Microsoft.AspNetCore.Mvc;
using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Filters;
using Web.Server.Services;

namespace Web.Server.Controllers.v1
{
    /// <summary>
    /// User management for Admins and Custodians. What a Custodian may not do is in UserManagementPolicy.
    /// </summary>
    [Route("api/v1/[controller]")]
    [ApiController]
    [RequireRole(RoleNames.Admin, RoleNames.Custodian)]
    public class UsersController : ControllerBase
    {
        private readonly IUserService _userService;
        private readonly ILogger<UsersController> _logger;
        private readonly IMapper _mapper;
        private readonly IContributionService _contributionService;

        public UsersController(
            ILogger<UsersController> logger,
            IMapper mapper,
            IUserService userService,
            IContributionService contributionService)
        {
            _logger = logger;
            _mapper = mapper;
            _userService = userService;
            _contributionService = contributionService;
        }

        [HttpGet]
        public async Task<ActionResult> GetUsers()
        {
            var response = new MessageEnvelope<IEnumerable<UserDTO>>(default!, new List<string>());
            try
            {
                var users = (await _userService.GetUsersAsync()).ToList();
                var summaries = await _contributionService.GetSummariesAsync(users);
                var userDTOs = _mapper.Map<List<UserDTO>>(users);
                foreach (var userDTO in userDTOs)
                {
                    userDTO.ContributionSummary = summaries.GetValueOrDefault(userDTO.ID);
                }

                response.Data = userDTOs;
                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching users.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // GET: api/Users/5
        [HttpGet("{id}")]
        public async Task<ActionResult> GetUser(int id)
        {
            var response = new MessageEnvelope<UserDTO>(default!, new List<string>());
            try
            {
                var user = await _userService.GetUserByIdAsync(id);

                if (user == null)
                {
                    return NotFound(new { data = new List<object>(), errors = new List<string> { "User not found." } });
                }

                var userDTO = _mapper.Map<UserDTO>(user);
                userDTO.ContributionSummary = await _contributionService.GetSummaryAsync(user);

                response.Data = userDTO;

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the user.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // GET: api/users?email={emailAddress}
        [HttpGet("by-email")]
        public async Task<ActionResult> GetUserByEmail([FromQuery] string email)
        {
            var response = new MessageEnvelope<UserDTO>(default!, new List<string>());
            try
            {
                var user = await _userService.GetUserByEmailAsync(email);

                if (user == null)
                {
                    return NotFound(new { data = new List<object>(), errors = new List<string> { "User not found." } });
                }

                var userDTO = _mapper.Map<UserDTO>(user);

                response.Data = userDTO;

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the user.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // POST: api/Users
        [HttpPost]
        public async Task<ActionResult> PostUser(CreateUserDTO createUser)
        {
            var response = new MessageEnvelope<UserDTO>(default!, new List<string>());
            try
            {
                if (Refuse(target: null, createUser.Roles) is { } refusal)
                {
                    return refusal;
                }

                var existingUser = await _userService.GetUserByEmailAsync(createUser.Email);
                if (existingUser != null)
                {
                    response.Errors.Add("A user with this email already exists.");
                    return BadRequest(response);
                }

                var user = _mapper.Map<User>(createUser);

                // Manually resolve roles and build UserRoles
                if (createUser.Roles != null && createUser.Roles.Count > 0)
                {
                    user.UserRoles = new List<UserRole>();
                    foreach (var roleName in createUser.Roles)
                    {
                        var role = await _userService.GetRoleByNameAsync(roleName); // You may need to add this method to your service
                        if (role != null)
                        {
                            user.UserRoles.Add(new UserRole
                            {
                                RoleId = role.RoleId,
                                Role = role,
                                AssignedAt = DateTime.UtcNow
                            });
                        }
                    }
                }

                var createdUser = await _userService.CreateUserAsync(user);
                response.Data = _mapper.Map<UserDTO>(createdUser);
                response.Data.ContributionSummary = await _contributionService.GetSummaryAsync(createdUser);
                return CreatedAtAction("GetUser", new { id = response.Data.ID }, response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while creating the user.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // PUT: api/Users/5
        [HttpPut("{id}")]
        public async Task<IActionResult> PutUser(int id, UpdateUserDTO updateUser)
        {
            var response = new MessageEnvelope<UserDTO>(default!, new List<string>());
            try
            {
                if (id != updateUser.ID)
                {
                    return BadRequest();
                }

                var target = await _userService.GetUserByIdAsync(id);
                if (target == null)
                {
                    return NotFound();
                }

                if (Refuse(target, updateUser.Roles) is { } refusal)
                {
                    return refusal;
                }

                var existingUser = await _userService.GetUserByEmailAsync(updateUser.Email);
                if (existingUser == null)
                {
                    response.Errors.Add("No user with this email exists.");
                    return BadRequest(response);
                }

                var user = _mapper.Map<User>(updateUser);

                // Build UserRoles with only key properties
                user.UserRoles = new List<UserRole>();
                if (updateUser.Roles != null && updateUser.Roles.Count > 0)
                {
                    foreach (var roleName in updateUser.Roles)
                    {
                        var role = await _userService.GetRoleByNameAsync(roleName);
                        if (role != null)
                        {
                            user.UserRoles.Add(new UserRole
                            {
                                UserId = id,
                                RoleId = role.RoleId,
                                AssignedAt = DateTime.UtcNow
                            });
                        }
                    }
                }

                User updatedUser;
                try
                {
                    updatedUser = await _userService.UpdateUserAsync(id, user);
                }
                catch (KeyNotFoundException)
                {
                    return NotFound();
                }

                response.Data = _mapper.Map<UserDTO>(updatedUser);
                response.Data.ContributionSummary = await _contributionService.GetSummaryAsync(updatedUser);
                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while updating the user.");
                response.Errors.Add(ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, response);
            }
        }

        // DELETE: api/Users/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteUser(int id)
        {
            try
            {
                var target = await _userService.GetUserByIdAsync(id);
                if (target == null)
                {
                    return NotFound();
                }

                if (Refuse(target, []) is { } refusal)
                {
                    return refusal;
                }

                var success = await _userService.DeleteUserAsync(id);
                if (!success)
                {
                    return NotFound();
                }

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while deleting user {UserId}.", id);
                return StatusCode(StatusCodes.Status500InternalServerError, new { error = ex.Message });
            }
        }

        /// <summary>
        /// Returns a 403 result when UserManagementPolicy refuses the signed-in user's change, or null when it is allowed.
        /// </summary>
        private ObjectResult? Refuse(User? target, IEnumerable<string>? requestedRoles)
        {
            var actor = RequireRoleAttribute.GetCurrentUser(HttpContext);
            var refusal = actor == null
                ? "You do not have permission to do this."
                : UserManagementPolicy.GetRefusal(actor, target, requestedRoles ?? []);

            return refusal == null
                ? null
                : StatusCode(StatusCodes.Status403Forbidden, new MessageEnvelope<UserDTO?>(null, [refusal]));
        }
    }
}

