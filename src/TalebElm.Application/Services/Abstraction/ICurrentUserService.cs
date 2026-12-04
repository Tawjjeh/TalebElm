namespace TalebElm.Application.Services.Abstraction;

/// <summary>
/// Reads the authenticated user from the current request. Implemented in the API layer;
/// Application services depend only on this interface, never on <c>HttpContext</c>.
/// </summary>
public interface ICurrentUserService
{
    /// <summary>The authenticated user's id, or <c>null</c> when the request is anonymous.</summary>
    string? UserId();
}
