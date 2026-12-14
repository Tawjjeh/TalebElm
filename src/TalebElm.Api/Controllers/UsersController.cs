using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalebElm.Api.RateLimiting;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Enums;

namespace TalebElm.Api.Controllers;

/// <summary>User profile and Admin user-management endpoints.</summary>
[Route("api/[controller]")]
[ApiController]
public class UsersController(IUserService userService,
                             ICodeforcesChallengeService challengeService) : ControllerBase
{
    /// <summary>Gets the authenticated caller's own user profile.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileResponse>> GetMe()
    {
        var callerId = GetCallerId();
        if (callerId is null)
            return Unauthorized();

        var profile = await userService.GetByIdAsync(callerId.Value, HttpContext.RequestAborted);
        return Ok(profile);
    }

    /// <summary>Lists users with pagination (Admin only).</summary>
    [HttpGet]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(PagedResult<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<UserProfileResponse>>> GetPaged(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await userService.GetPagedAsync(page, pageSize, HttpContext.RequestAborted);
        return Ok(result);
    }

    /// <summary>Gets a user profile by ID (own user or Admin only).</summary>
    [HttpGet("{id:guid}")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileResponse>> GetById([FromRoute] Guid id)
    {
        var callerId = GetCallerId();
        if (callerId is null)
            return Unauthorized();

        if (callerId.Value != id && !User.IsInRole(UserRole.Admin.ToString()))
            return Forbid();

        var profile = await userService.GetByIdAsync(id, HttpContext.RequestAborted);
        return Ok(profile);
    }

    /// <summary>Creates a user account with a hashed password and role (Admin only).</summary>
    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserProfileResponse>> Create([FromBody] AdminCreateUserRequest request)
    {
        var created = await userService.AdminCreateAsync(request, HttpContext.RequestAborted);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPost("me/external-accounts/codeforces")]
    [Authorize(Policy = "StudentOnly")]
    [ProducesResponseType(typeof(ExternalAccountResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExternalAccountResponse>> GenerateChallenge([FromBody] GenerateCodeforcesChallengeRequestDTO request)
    {
        var callerId = GetCallerId();
        if (callerId is null)
            return Unauthorized();

        var created = await challengeService.GenerateChallengeAsync(
            callerId.Value, request.Handle, HttpContext.RequestAborted);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPost("me/external-accounts/codeforces/verify")]
    [Authorize(Policy = "StudentOnly")]
    [EnableRateLimiting(CodeforcesHandleVerificationRateLimitOptions.PolicyName)]
    [ProducesResponseType(typeof(ExternalAccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ExternalAccountResponse>> VerifyCodeforcesHandleOwnership()
    {
        var callerId = GetCallerId();
        if (callerId is null)
            return Unauthorized();

        var verified = await challengeService.VerifyHandleOwnershipAsync(callerId.Value, HttpContext.RequestAborted);
        return Ok(verified);
    }

    /// <summary>Updates a user's name, normalized email, and role (Admin only).</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserProfileResponse>> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateUserRequest request)
    {
        var updated = await userService.UpdateAsync(id, request, HttpContext.RequestAborted);
        return Ok(updated);
    }

    /// <summary>Deletes a user when no enrollments or progress exist (Admin only).</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] Guid id)
    {
        await userService.DeleteAsync(id, HttpContext.RequestAborted);
        return NoContent();
    }

    private Guid? GetCallerId()
    {
        var claim = User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var callerId) ? callerId : null;
    }
}
