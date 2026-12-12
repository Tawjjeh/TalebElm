using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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

    /// <summary>
    /// Updates an existing lesson and reorders siblings within its module when Order changes.
    /// </summary>
    /// <param name="lessonId">The unique identifier of the lesson to update.</param>
    /// <param name="request">The updated lesson fields.</param>
    /// <response code="200">Returns the updated lesson.</response>
    /// <response code="400">One or more fields are invalid or the order is out of range.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The lesson was not found.</response>
    [HttpPut("{lessonId:guid}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(LessonDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateLessonAsync(Guid lessonId, [FromBody] UpdateLessonRequest request)
    {
        var updated = await lessonService.UpdateAsync(lessonId, request, HttpContext.RequestAborted);
        return Ok(updated);
    }

    /// <summary>
    /// Deletes a lesson, removes its lesson-resource links, and compacts remaining sibling orders.
    /// </summary>
    /// <param name="lessonId">The unique identifier of the lesson to delete.</param>
    /// <response code="204">The lesson was deleted and remaining sibling orders were compacted.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The lesson was not found.</response>
    [HttpDelete("{lessonId:guid}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteLessonAsync(Guid lessonId)
    {
        await lessonService.DeleteAsync(lessonId, HttpContext.RequestAborted);
        return NoContent();
    }
}
