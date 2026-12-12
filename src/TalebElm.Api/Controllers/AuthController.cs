using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(IAuthService authService) : ControllerBase
{
    /// <summary>
    /// Registers a new student account and returns a signed JWT bearer access token.
    /// </summary>
    /// <param name="request">The registration details.</param>
    /// <response code="201">Account created; returns the access token and safe user summary.</response>
    /// <response code="400">One or more fields failed validation.</response>
    /// <response code="409">An account with this email already exists.</response>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokenResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register([FromBody] RegisterRequestDTO request)
    {
        var result = await authService.RegisterAsync(request, HttpContext.RequestAborted);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// Authenticates an existing user by email and password and returns a signed JWT bearer access token.
    /// </summary>
    /// <param name="request">The login credentials.</param>
    /// <response code="200">Authentication succeeded; returns the access token and safe user summary.</response>
    /// <response code="400">Email or password format failed validation.</response>
    /// <response code="401">Invalid email or password.</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequestDTO request)
    {
        var result = await authService.LoginAsync(request, HttpContext.RequestAborted);
        return Ok(result);
    }
}
