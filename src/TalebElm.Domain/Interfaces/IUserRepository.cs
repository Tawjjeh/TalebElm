using TalebElm.Domain.Entities;

namespace TalebElm.Domain.Interfaces;

public interface IUserRepository : IRepository<User>
{
    Task<(IReadOnlyList<User> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<bool> ExistsByEmailAsync(
        string normalizedEmail,
        Guid? excludeId = null,
        CancellationToken ct = default);

    void Remove(User entity);

    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
}