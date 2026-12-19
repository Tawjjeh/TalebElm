using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ModulesController(
    ILessonService lessonService,
    IExamService examService,
    IModuleProblemService moduleProblemService,
    IModuleService moduleService) : ControllerBase
{
    [HttpGet("{moduleId:guid}/lessons")]
    [Authorize(Policy = "StudentOnly")]
    [ProducesResponseType(typeof(IReadOnlyList<LessonResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetModuleLessonsAsync(Guid moduleId)
    {
        var lessons = await lessonService.GetByModuleAsync(moduleId, HttpContext.RequestAborted);

        return Ok(lessons);
    }

    /// <summary>
    /// Retrieves the learner-safe view of a module's exam.
    /// </summary>
    /// <param name="moduleId">The unique identifier of the module.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">Returns the module's exam without the answer key.</response>
    /// <response code="401">The learner is not authenticated.</response>
    /// <response code="403">The module is locked for the learner.</response>
    /// <response code="404">The module has no exam.</response>
    [HttpGet("{moduleId:guid}/exam")]
    [Authorize(Policy = "StudentOnly")]
    [ProducesResponseType(typeof(ExamDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetExam(Guid moduleId, CancellationToken ct = default)
    {
        var learnerId = GetLearnerId();
        if (learnerId is null)
            return Unauthorized();

        var exam = await examService.GetDetailByModuleForLearnerAsync(learnerId.Value, moduleId, ct);
        return Ok(exam);
    }

    /// <summary>
    /// Gets the ordered practice problems of a module with the caller's completion state.
    /// </summary>
    /// <param name="moduleId">The unique identifier of the module.</param>
    /// <response code="200">Returns the ordered problems with the learner's completion state.</response>
    /// <response code="401">The learner is not authenticated.</response>
    /// <response code="403">The module is locked for the learner.</response>
    /// <response code="404">The module does not exist or its Track is not published.</response>
    [HttpGet("{moduleId:guid}/problems")]
    [Authorize(Policy = "StudentOnly")]
    [ProducesResponseType(typeof(IReadOnlyList<ModuleProblemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetModuleProblemsAsync(Guid moduleId)
    {
        var learnerId = GetLearnerId();
        if (learnerId is null)
            return Unauthorized();

        var problems = await moduleProblemService.GetForLearnerAsync(
            learnerId.Value,
            moduleId,
            HttpContext.RequestAborted);

        return Ok(problems);
    }

    /// <summary>
    /// Creates a new lesson within a module and shifts sibling orders atomically.
    /// </summary>
    /// <param name="moduleId">The parent module identifier.</param>
    /// <param name="request">The lesson creation payload.</param>
    /// <response code="201">Returns the created lesson.</response>
    /// <response code="400">One or more fields are invalid or the order is out of range.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The parent module was not found.</response>
    [HttpPost("{moduleId:guid}/lessons")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(LessonDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateLessonAsync(Guid moduleId, [FromBody] CreateLessonRequest request)
    {
        if (request.ModuleId != Guid.Empty && request.ModuleId != moduleId)
            throw new DomainValidationException("ModuleId in request body must match the route moduleId.");

        var effectiveRequest = request.ModuleId == Guid.Empty
            ? request with { ModuleId = moduleId }
            : request;

        var created = await lessonService.CreateAsync(effectiveRequest, HttpContext.RequestAborted);
        return Created($"/api/lessons/{created.Id}", created);
    }

    /// <summary>
    /// Creates a new module within a track and shifts sibling orders atomically.
    /// </summary>
    /// <param name="trackId">The parent track identifier.</param>
    /// <param name="request">The module creation payload.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="201">Returns the created module.</response>
    /// <response code="400">One or more fields are invalid, the order is out of range, or the body track id does not match the route.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The parent track was not found.</response>
    [HttpPost("/api/tracks/{trackId:guid}/modules")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(ModuleResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateModuleAsync(
        Guid trackId,
        [FromBody] CreateModuleRequest request,
        CancellationToken ct = default)
    {
        var created = await moduleService.CreateAsync(trackId, request, ct);
        return Created($"/api/modules/{created.Id}", created);
    }

    /// <summary>
    /// Updates a module and reorders siblings within its track when Order changes.
    /// </summary>
    /// <param name="moduleId">The unique identifier of the module to update.</param>
    /// <param name="request">The updated module fields.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns the updated module.</response>
    /// <response code="400">One or more fields are invalid, the order is out of range, or the body track id does not match the module.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The module was not found.</response>
    [HttpPut("{moduleId:guid}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(ModuleResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateModuleAsync(
        Guid moduleId,
        [FromBody] UpdateModuleRequest request,
        CancellationToken ct = default)
    {
        var updated = await moduleService.UpdateAsync(moduleId, request, ct);
        return Ok(updated);
    }

    /// <summary>
    /// Deletes a module that has no lessons, exam, or learner progress, and compacts the remaining sibling orders.
    /// </summary>
    /// <param name="moduleId">The unique identifier of the module to delete.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="204">The module was deleted and remaining sibling orders were compacted.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The module was not found.</response>
    /// <response code="409">The module still has lessons, an exam, or learner progress.</response>
    [HttpDelete("{moduleId:guid}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteModuleAsync(Guid moduleId, CancellationToken ct = default)
    {
        await moduleService.DeleteAsync(moduleId, ct);
        return NoContent();
    }

    private Guid? GetLearnerId()
    {
        var claim = ControllerContext?.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var learnerId) ? learnerId : null;
    }
}
