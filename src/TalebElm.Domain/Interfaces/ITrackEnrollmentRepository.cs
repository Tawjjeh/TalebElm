using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface ITrackEnrollmentRepository : IRepository<TrackEnrollment>
{
    Task<bool> ExistsAsync(Guid userId, Guid trackId, CancellationToken ct = default);

    Task<bool> ExistsForTrackAsync(Guid trackId, CancellationToken ct = default);
}
