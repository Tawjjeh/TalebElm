namespace TalebElm.Application.DTOs;

/// <summary>
/// Represents the data used to update an existing track. Only draft tracks can
/// be edited.
/// </summary>
/// <param name="Name">The new name of the track. Required, at most 150 characters.</param>
/// <param name="Description">The new description of the track. Required, at most 1000 characters.</param>
public record UpdateTrackRequest(string Name, string Description);
