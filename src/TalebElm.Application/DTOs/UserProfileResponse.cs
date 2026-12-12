namespace TalebElm.Application.DTOs;

/// <summary>
/// Represents a learner or admin user profile without credential fields.
/// </summary>
public record UserProfileResponse(
    Guid Id,
    string Name,
    string Email,
    int Role,
    DateTime JoinedAt);
