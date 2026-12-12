using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/users/me/external-accounts")]
public class ExternalAccountsController(IGitHubOAuthService gitHubOAuthService) : ControllerBase
{
    /// <summary>
    /// Initiates GitHub OAuth account linking and returns an authorize URL containing
    /// a signed single-use 10-minute state bound to the authenticated user.
    /// </summary>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns the GitHub OAuth authorize URL.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="404">The authenticated user record was not found.</response>
    /// <response code="409">The user already has a verified GitHub account.</response>
    /// <response code="503">GitHub OAuth is not configured.</response>
    [HttpPost("github/start")]
    [Authorize(Policy = "StudentOnly")]
    [ProducesResponseType(typeof(GitHubOAuthStartResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> StartGitHubOAuth(CancellationToken ct = default)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var result = await gitHubOAuthService.StartAsync(userId, ct);
        return Ok(result);
    }
}
