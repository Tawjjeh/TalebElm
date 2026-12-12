using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/modules/{moduleId:guid}/problems")]
public class ModuleProblemsController(IModuleProblemService moduleProblemService) : ControllerBase
{
    /// <summary>
    /// Returns the ordered practice problems assigned to an unlocked module along with the
    /// authenticated learner's personal completion status.
    /// </summary>
    /// <param name="moduleId">The module identifier.</param>
    /// <response code="200">Returns ordered module problems with per-learner completion state.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The learner has not unlocked this module.</response>
    /// <response code="404">The module does not exist or belongs to an unpublished track.</response>
    [HttpGet]
    [Authorize(Policy = "StudentOnly")]
    [ProducesResponseType(typeof(IReadOnlyList<ModuleProblemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetModuleProblems(Guid moduleId)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var problems = await moduleProblemService.GetForModuleAsync(
            moduleId,
            userId,
            HttpContext.RequestAborted);

        return Ok(problems);
    }
}
