using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;

namespace TalebElm.Application.Services.Abstraction;

public interface IAuthService
{
    Task<AuthTokenResponse> RegisterAsync(RegisterRequestDTO request, CancellationToken ct = default);
    Task<AuthTokenResponse> LoginAsync(LoginRequestDTO request, CancellationToken ct = default);
}
