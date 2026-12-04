using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LessonsController(ILessonService lessonService) : ControllerBase
{
    [HttpGet("{lessonId:guid}")]
    [Authorize(Policy = "StudentOnly")]
    [ProducesResponseType(typeof(LessonDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLessonAsync(Guid lessonId)
    {
        var lesson = await lessonService.GetByIdAsync(lessonId, HttpContext.RequestAborted);

        return Ok(lesson);
    }
}
