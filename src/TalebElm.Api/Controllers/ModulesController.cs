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
    IModuleProblemService moduleProblemService) : ControllerBase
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

    private Guid? GetLearnerId()
    {
        var claim = ControllerContext?.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var learnerId) ? learnerId : null;
    }
}
