using Microsoft.EntityFrameworkCore;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Infrastructure.Persistence.Repositories;

public class UserRepository(AppDbContext context) : IUserRepository
{
    public async Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await context.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct = default)
        => await context.Users.AsNoTracking().ToListAsync(ct);

    public async Task AddAsync(User entity, CancellationToken ct = default)
        => await context.Users.AddAsync(entity, ct);

    public async Task<(IReadOnlyList<User> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = context.Users.AsNoTracking();
        var totalCount = await query.CountAsync(ct);

        var offset = (long)(page - 1) * pageSize;
        if (offset >= totalCount || offset > int.MaxValue)
            return ([], totalCount);

        var items = await query
            .OrderBy(u => u.JoinedAt)
            .ThenBy(u => u.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, totalCount);
    }

    public async Task<bool> ExistsByEmailAsync(
        string normalizedEmail,
        Guid? excludeId = null,
        CancellationToken ct = default)
    {
        var query = context.Users
            .AsNoTracking()
            .Where(u => u.Email.ToLower() == normalizedEmail);

        if (excludeId is not null)
            query = query.Where(u => u.Id != excludeId.Value);

        return await query.AnyAsync(ct);
    }

    public void Remove(User entity)
        => context.Users.Remove(entity);

    public async Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
        => await context.Users.FirstOrDefaultAsync(
            u => EF.Functions.Collate(u.Email, "NOCASE") == email, ct);
}