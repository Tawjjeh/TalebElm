using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

/// <summary>
/// Admin authoring of the practice problems attached to a Module.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = "AdminOnly")]
public class AdminModuleProblemsController(IModuleProblemAdminService problemService) : ControllerBase
{
    /// <summary>
    /// Lists the problems of a Module, ordered by their position.
    /// </summary>
    /// <param name="moduleId">The unique identifier of the Module.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns the Module's problems.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The Module does not exist.</response>
    [HttpGet("modules/{moduleId:guid}/problems")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminModuleProblemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByModule(Guid moduleId, CancellationToken ct = default)
        => Ok(await problemService.GetByModuleAsync(moduleId, ct));

    /// <summary>
    /// Adds a problem to a Module.
    /// </summary>
    /// <param name="moduleId">The unique identifier of the Module.</param>
    /// <param name="request">The problem details.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="201">Returns the created problem.</response>
    /// <response code="400">The request breaks a validation rule.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The Module does not exist.</response>
    /// <response code="409">Another problem in the Module already uses the same order.</response>
    [HttpPost("modules/{moduleId:guid}/problems")]
    [ProducesResponseType(typeof(AdminModuleProblemResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        Guid moduleId,
        [FromBody] ModuleProblemRequest request,
        CancellationToken ct = default)
    {
        var problem = await problemService.CreateAsync(moduleId, request, ct);
        return StatusCode(StatusCodes.Status201Created, problem);
    }

    /// <summary>
    /// Updates a problem. A problem never moves to another Module.
    /// </summary>
    /// <param name="problemId">The unique identifier of the problem.</param>
    /// <param name="request">The new problem details.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns the updated problem.</response>
    /// <response code="400">The request breaks a validation rule.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The problem does not exist.</response>
    /// <response code="409">Another problem in the Module already uses the same order.</response>
    [HttpPut("problems/{problemId:guid}")]
    [ProducesResponseType(typeof(AdminModuleProblemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid problemId,
        [FromBody] ModuleProblemRequest request,
        CancellationToken ct = default)
        => Ok(await problemService.UpdateAsync(problemId, request, ct));

    /// <summary>
    /// Deletes a problem that no learner has completed.
    /// </summary>
    /// <param name="problemId">The unique identifier of the problem.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="204">The problem was deleted.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The problem does not exist.</response>
    /// <response code="409">Learners have already completed the problem.</response>
    [HttpDelete("problems/{problemId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid problemId, CancellationToken ct = default)
    {
        await problemService.DeleteAsync(problemId, ct);
        return NoContent();
    }
}
