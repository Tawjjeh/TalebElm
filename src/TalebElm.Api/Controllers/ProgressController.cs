using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ProgressController(IUserProgressService progressService) : ControllerBase
    {
        [HttpGet("me")]
        [Authorize(Policy = "StudentOnly")]
        [ProducesResponseType(typeof(IReadOnlyList<ProgressResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> GetMyProgress()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!Guid.TryParse(userId, out var studentId))
                return Unauthorized();

            var progress = await progressService.GetMyProgressAsync(
                studentId,
                HttpContext.RequestAborted);

            return Ok(progress);
        }

        [HttpGet("me/tracks/{trackId}")]
        [Authorize(Policy = "StudentOnly")]
        [ProducesResponseType(typeof(IReadOnlyList<ProgressResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetByTrack(Guid trackId)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!Guid.TryParse(userId, out var studentId))
                return Unauthorized();

            var progress = await progressService.GetByTrackAsync(
                studentId,
                trackId,
                HttpContext.RequestAborted);

            return Ok(progress);
        }
    }
}
