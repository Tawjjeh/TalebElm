using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/admin/tasks")]
[Authorize(Policy = "AdminOnly")]
public class AdminTasksController(IGitHubTaskAdminService taskAdminService) : ControllerBase
{
    /// <summary>
    /// Lists all authored GitHub task definitions.
    /// </summary>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns all GitHub tasks.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<GitHubTaskResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll(CancellationToken ct = default)
    {
        var tasks = await taskAdminService.GetAllAsync(ct);
        return Ok(tasks);
    }

    /// <summary>
    /// Retrieves a GitHub task definition along with its versions.
    /// </summary>
    /// <param name="taskId">The unique identifier of the GitHub task.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns the task and its versions.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The task was not found.</response>
    [HttpGet("{taskId:guid}")]
    [ProducesResponseType(typeof(GitHubTaskDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid taskId, CancellationToken ct = default)
    {
        var task = await taskAdminService.GetByIdAsync(taskId, ct);
        return Ok(task);
    }

    /// <summary>
    /// Creates a new GitHub task definition.
    /// </summary>
    /// <param name="request">The task definition fields.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="201">Returns the created task.</response>
    /// <response code="400">One or more fields failed validation.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    [HttpPost]
    [ProducesResponseType(typeof(GitHubTaskResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Create([FromBody] CreateGitHubTaskRequest request, CancellationToken ct = default)
    {
        var created = await taskAdminService.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { taskId = created.Id }, created);
    }

    /// <summary>
    /// Updates an existing GitHub task definition.
    /// </summary>
    /// <param name="taskId">The unique identifier of the GitHub task.</param>
    /// <param name="request">The updated task definition fields.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns the updated task.</response>
    /// <response code="400">One or more fields failed validation.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The task was not found.</response>
    [HttpPut("{taskId:guid}")]
    [ProducesResponseType(typeof(GitHubTaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid taskId,
        [FromBody] UpdateGitHubTaskRequest request,
        CancellationToken ct = default)
    {
        var updated = await taskAdminService.UpdateAsync(taskId, request, ct);
        return Ok(updated);
    }

    /// <summary>
    /// Creates a new pinned TaskVersion release for a GitHub task.
    /// </summary>
    /// <param name="taskId">The unique identifier of the GitHub task.</param>
    /// <param name="request">The task version release fields.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="201">Returns the created task version.</response>
    /// <response code="400">One or more fields failed validation.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The task was not found.</response>
    /// <response code="409">The task already has an Active version or the VersionTag already exists on this task.</response>
    [HttpPost("{taskId:guid}/versions")]
    [ProducesResponseType(typeof(TaskVersionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateVersion(
        Guid taskId,
        [FromBody] CreateTaskVersionRequest request,
        CancellationToken ct = default)
    {
        var created = await taskAdminService.CreateVersionAsync(taskId, request, ct);
        return CreatedAtAction(nameof(GetById), new { taskId }, created);
    }

    /// <summary>
    /// Updates an existing TaskVersion release (including status transitions).
    /// </summary>
    /// <param name="taskId">The unique identifier of the GitHub task.</param>
    /// <param name="versionId">The unique identifier of the task version.</param>
    /// <param name="request">The updated task version fields.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <response code="200">Returns the updated task version.</response>
    /// <response code="400">One or more fields failed validation.</response>
    /// <response code="401">The caller is not authenticated.</response>
    /// <response code="403">The caller is not an admin.</response>
    /// <response code="404">The task or task version was not found.</response>
    /// <response code="409">Another version of this task is already Active or uses the same VersionTag.</response>
    [HttpPut("{taskId:guid}/versions/{versionId:guid}")]
    [ProducesResponseType(typeof(TaskVersionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateVersion(
        Guid taskId,
        Guid versionId,
        [FromBody] UpdateTaskVersionRequest request,
        CancellationToken ct = default)
    {
        var updated = await taskAdminService.UpdateVersionAsync(taskId, versionId, request, ct);
        return Ok(updated);
    }
}
