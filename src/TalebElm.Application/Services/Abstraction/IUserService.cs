using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;

namespace TalebElm.Application.Services.Abstraction;

public interface IUserService
{
    Task<IReadOnlyList<UserResponse>> GetAllAsync(CancellationToken ct = default);
    Task<UserResponse> CreateAsync(CreateUserRequest request, CancellationToken ct = default);
    Task<UserProfileResponse> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<UserProfileResponse>> GetPagedAsync(int page = 1, int pageSize = 20, CancellationToken ct = default);
    Task<UserProfileResponse> AdminCreateAsync(AdminCreateUserRequest request, CancellationToken ct = default);
    Task<UserProfileResponse> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
