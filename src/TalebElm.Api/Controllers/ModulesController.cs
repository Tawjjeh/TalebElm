using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ModulesController(ILessonService lessonService) : ControllerBase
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
}
