namespace TalebElm.Application.DTOs.Requests;

/// <summary>
/// Admin request payload for updating a user's name, email, and role.
/// </summary>
public record UpdateUserRequest(
    string Name,
    string Email,
    int Role);
