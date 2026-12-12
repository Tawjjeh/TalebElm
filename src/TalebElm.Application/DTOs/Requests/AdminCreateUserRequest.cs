namespace TalebElm.Application.DTOs.Requests;

/// <summary>
/// Admin request payload for provisioning a user account with role and password.
/// </summary>
public record AdminCreateUserRequest(
    string Name,
    string Email,
    string Password,
    int Role);
