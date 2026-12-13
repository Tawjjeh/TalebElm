using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Api.RateLimiting;
using TalebElm.Domain.Enums;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/module-problems")]
public class ModuleProblemsController(
    IModuleProblemVerificationService verificationService,
    ICurrentUserService currentUserService) : ControllerBase
{
    [HttpPost("{moduleProblemId:guid}/verify")]
    [Authorize(Policy = "StudentOnly")]
    [EnableRateLimiting(ModuleProblemVerificationRateLimitOptions.PolicyName)]
    [ProducesResponseType(typeof(VerificationOutcome), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Verify(Guid moduleProblemId,
                                 [FromBody] ModuleProblemRequestDTO request)
    {
        if (!Guid.TryParse(currentUserService.UserId(), out var userId))
            return Unauthorized();
        var outcome = await verificationService.VerifyAsync(userId, moduleProblemId, request.repositoryName ?? string.Empty, HttpContext.RequestAborted);
        if (outcome.Success)
            return Ok(outcome);
        return outcome.Reason switch
        {
            VerificationFailureReason.RepositoryNotOwnedByUser => Forbid(),
            VerificationFailureReason.ProviderUnavailable => StatusCode(StatusCodes.Status503ServiceUnavailable),
            _ => BadRequest(outcome)
        };
    }
}
