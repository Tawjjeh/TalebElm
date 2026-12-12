using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalebElm.Api.RateLimiting;
using NotImplementedException = TalebElm.Domain.Exceptions.NotImplementedException;

namespace TalebElm.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    [HttpPost("login")]
    [EnableRateLimiting(LoginRateLimitOptions.PolicyName)]
    public IActionResult Login() => throw new NotImplementedException("Login is not implemented yet.");
}
