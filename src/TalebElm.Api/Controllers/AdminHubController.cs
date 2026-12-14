using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

/// <summary>Admin curation endpoints for the Public Resource Hub.</summary>
[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/hub")]
public sealed class AdminHubController(IResourceHubAdminService hubAdminService) : ControllerBase
{
    /// <summary>Creates a curated hub resource.</summary>
    [HttpPost("resources")]
    [ProducesResponseType(typeof(ResourceResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ResourceResponse>> CreateResource(
        [FromBody] CreateResourceRequest request)
    {
        var created = await hubAdminService.CreateResourceAsync(
            request, GetAdminId(), HttpContext.RequestAborted);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Updates an existing hub resource.</summary>
    [HttpPut("resources/{id:guid}")]
    [ProducesResponseType(typeof(ResourceResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ResourceResponse>> UpdateResource(
        [FromRoute] Guid id,
        [FromBody] UpdateResourceRequest request)
    {
        var updated = await hubAdminService.UpdateResourceAsync(
            id, request, HttpContext.RequestAborted);
        return Ok(updated);
    }

    /// <summary>Updates the moderation/health status of a hub resource.</summary>
    [HttpPut("resources/{id:guid}/status")]
    [ProducesResponseType(typeof(ResourceResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ResourceResponse>> UpdateResourceStatus(
        [FromRoute] Guid id,
        [FromBody] UpdateResourceStatusRequest request)
    {
        var updated = await hubAdminService.UpdateResourceStatusAsync(
            id, request, HttpContext.RequestAborted);
        return Ok(updated);
    }

    /// <summary>Deletes a hub resource unless referenced by a lesson.</summary>
    [HttpDelete("resources/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteResource([FromRoute] Guid id)
    {
        await hubAdminService.DeleteResourceAsync(id, HttpContext.RequestAborted);
        return NoContent();
    }

    /// <summary>Creates a technology node in the hub hierarchy.</summary>
    [HttpPost("technologies")]
    [ProducesResponseType(typeof(TechnologyResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TechnologyResponse>> CreateTechnology(
        [FromBody] CreateTechnologyRequest request)
    {
        var created = await hubAdminService.CreateTechnologyAsync(
            request, HttpContext.RequestAborted);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Updates an existing technology node.</summary>
    [HttpPut("technologies/{id:guid}")]
    [ProducesResponseType(typeof(TechnologyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TechnologyResponse>> UpdateTechnology(
        [FromRoute] Guid id,
        [FromBody] UpdateTechnologyRequest request)
    {
        var updated = await hubAdminService.UpdateTechnologyAsync(
            id, request, HttpContext.RequestAborted);
        return Ok(updated);
    }

    /// <summary>Deletes a technology node when it has no child technologies.</summary>
    [HttpDelete("technologies/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteTechnology([FromRoute] Guid id)
    {
        await hubAdminService.DeleteTechnologyAsync(id, HttpContext.RequestAborted);
        return NoContent();
    }

    private Guid? GetAdminId()
    {
        var claim = User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var adminId) ? adminId : null;
    }
}
