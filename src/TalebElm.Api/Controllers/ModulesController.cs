using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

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
}
