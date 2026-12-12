using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.DTOs;
using TalebElm.Application.DTOs.Requests;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Validators;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using DomainValidationException = TalebElm.Domain.Exceptions.ValidationException;
using FluentValidationException = FluentValidation.ValidationException;

namespace TalebElm.Application.Services.Concrete;

public class UserService : IUserService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IValidator<AdminCreateUserRequest> _adminCreateValidator;
    private readonly IValidator<UpdateUserRequest> _updateValidator;

    public UserService(IUnitOfWork unitOfWork)
        : this(
            unitOfWork,
            new PasswordHasher(),
            new AdminCreateUserRequestValidator(),
            new UpdateUserRequestValidator())
    {
    }

    [ActivatorUtilitiesConstructor]
    public UserService(
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IValidator<AdminCreateUserRequest> adminCreateValidator,
        IValidator<UpdateUserRequest> updateValidator)
    {
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _adminCreateValidator = adminCreateValidator;
        _updateValidator = updateValidator;
    }

    public async Task<IReadOnlyList<UserResponse>> GetAllAsync(CancellationToken ct = default)
    {
        var users = await _unitOfWork.Users.GetAllAsync(ct);
        return users
            .Select(user => new UserResponse(user.Id, user.Name, user.Email))
            .ToList();
    }

    public async Task<UserResponse> CreateAsync(CreateUserRequest request, CancellationToken ct = default)
    {
        var user = new User
        {
            Name = request.Name,
            Email = request.Email,
            JoinedAt = DateTime.UtcNow
        };

        await _unitOfWork.Users.AddAsync(user, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return new UserResponse(user.Id, user.Name, user.Email);
    }

    public async Task<UserProfileResponse> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"User '{id}' was not found.");

        return ToProfile(user);
    }

    public async Task<PagedResult<UserProfileResponse>> GetPagedAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        if (page < 1)
            throw new DomainValidationException("Page must be greater than or equal to 1.");

        if (pageSize < 1 || pageSize > 100)
            throw new DomainValidationException("PageSize must be between 1 and 100.");

        var (items, totalCount) = await _unitOfWork.Users.GetPagedAsync(page, pageSize, ct);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        return new PagedResult<UserProfileResponse>(
            items.Select(ToProfile).ToList(),
            page,
            pageSize,
            totalCount,
            totalPages);
    }

    public async Task<UserProfileResponse> AdminCreateAsync(
        AdminCreateUserRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validationResult = await _adminCreateValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
            throw new FluentValidationException(validationResult.Errors);

        var normalizedEmail = NormalizeEmail(request.Email);
        if (await _unitOfWork.Users.ExistsByEmailAsync(normalizedEmail, excludeId: null, ct))
            throw new ConflictException($"A user with email '{normalizedEmail}' already exists.");

        var user = new User
        {
            Name = request.Name.Trim(),
            Email = normalizedEmail,
            PasswordHash = _passwordHasher.HashPassword(request.Password),
            Role = (UserRole)request.Role,
            JoinedAt = DateTime.UtcNow
        };

        await _unitOfWork.Users.AddAsync(user, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return ToProfile(user);
    }

    public async Task<UserProfileResponse> UpdateAsync(
        Guid id,
        UpdateUserRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validationResult = await _updateValidator.ValidateAsync(request, ct);
        if (!validationResult.IsValid)
            throw new FluentValidationException(validationResult.Errors);

        var user = await _unitOfWork.Users.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"User '{id}' was not found.");

        var normalizedEmail = NormalizeEmail(request.Email);
        if (await _unitOfWork.Users.ExistsByEmailAsync(normalizedEmail, excludeId: id, ct))
            throw new ConflictException($"A user with email '{normalizedEmail}' already exists.");

        user.Name = request.Name.Trim();
        user.Email = normalizedEmail;
        user.Role = (UserRole)request.Role;

        await _unitOfWork.SaveChangesAsync(ct);

        return ToProfile(user);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"User '{id}' was not found.");

        _unitOfWork.Users.Remove(user);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static UserProfileResponse ToProfile(User user)
        => new(user.Id, user.Name, user.Email, (int)user.Role, user.JoinedAt);
}
