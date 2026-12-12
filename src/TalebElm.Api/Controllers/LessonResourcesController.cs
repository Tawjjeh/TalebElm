using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/lessons/{lessonId:guid}/resources")]
[Authorize(Policy = "AdminOnly")]
public class LessonResourcesController(ILessonResourceService lessonResourceService) : ControllerBase
{
    /// <summary>
    /// Adds a learning resource to a lesson and shifts sibling orders atomically.
    /// </summary>
    /// <param name="lessonId">The parent lesson identifier.</param>
    /// <param name="request">The learning resource fields.</param>
    /// <response code="201">Returns the created lesson resource.</response>
    /// <response code="400">One or more fields failed validation or order is out of range.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The parent lesson was not found.</response>
    [HttpPost]
    [ProducesResponseType(typeof(LessonResourceResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Add(Guid lessonId, [FromBody] CreateLessonResourceRequest request)
    {
        var created = await lessonResourceService.AddAsync(lessonId, request, HttpContext.RequestAborted);
        return Created($"/api/lessons/{lessonId}", created);
    }

    /// <summary>
    /// Updates an existing lesson resource and reorders siblings when Order changes.
    /// </summary>
    /// <param name="lessonId">The parent lesson identifier.</param>
    /// <param name="resourceId">The lesson resource identifier.</param>
    /// <param name="request">The updated learning resource fields.</param>
    /// <response code="200">Returns the updated lesson resource.</response>
    /// <response code="400">One or more fields failed validation or order is out of range.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The lesson or lesson resource was not found.</response>
    [HttpPut("{resourceId:guid}")]
    [ProducesResponseType(typeof(LessonResourceResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid lessonId,
        Guid resourceId,
        [FromBody] UpdateLessonResourceRequest request)
    {
        var updated = await lessonResourceService.UpdateAsync(lessonId, resourceId, request, HttpContext.RequestAborted);
        return Ok(updated);
    }

    /// <summary>
    /// Removes a resource from a lesson and compacts remaining sibling orders to 1..N.
    /// </summary>
    /// <param name="lessonId">The parent lesson identifier.</param>
    /// <param name="resourceId">The lesson resource identifier.</param>
    /// <response code="204">The lesson resource was removed and sibling orders were compacted.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The lesson or lesson resource was not found.</response>
    [HttpDelete("{resourceId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Remove(Guid lessonId, Guid resourceId)
    {
        await lessonResourceService.RemoveAsync(lessonId, resourceId, HttpContext.RequestAborted);
        return NoContent();
    }
}
