using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;
using TalebElm.Domain.Enums;

namespace TalebElm.Application.Services.Concrete;

public class ModuleProblemAdminService(
    IUnitOfWork unitOfWork,
    IValidator<ModuleProblemRequest> validator) : IModuleProblemAdminService
{
    public async Task<IReadOnlyList<AdminModuleProblemResponse>> GetByModuleAsync(
        Guid moduleId,
        CancellationToken ct = default)
    {
        await EnsureModuleExistsAsync(moduleId, ct);

        var problems = await unitOfWork.ModuleProblems.GetByModuleAsync(moduleId, ct);
        return problems.Select(ToResponse).ToList();
    }

    public async Task<AdminModuleProblemResponse> CreateAsync(
        Guid moduleId,
        ModuleProblemRequest request,
        CancellationToken ct = default)
    {
        await ValidateAsync(request, ct);
        await EnsureGitHubTaskExistsAsync(request, ct);
        await EnsureModuleExistsAsync(moduleId, ct);
        await EnsureOrderIsFreeAsync(moduleId, request.Order, excludeProblemId: null, ct);

        var problem = new ModuleProblem { ModuleId = moduleId };
        Apply(problem, request);

        await unitOfWork.ModuleProblems.AddAsync(problem, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToResponse(problem);
    }

    public async Task<AdminModuleProblemResponse> UpdateAsync(
        Guid problemId,
        ModuleProblemRequest request,
        CancellationToken ct = default)
    {
        await ValidateAsync(request, ct);
        await EnsureGitHubTaskExistsAsync(request, ct);

        var problem = await GetProblemAsync(problemId, ct);
        await EnsureOrderIsFreeAsync(problem.ModuleId, request.Order, problem.Id, ct);

        Apply(problem, request);
        await unitOfWork.SaveChangesAsync(ct);

        return ToResponse(problem);
    }

    public async Task DeleteAsync(Guid problemId, CancellationToken ct = default)
    {
        var problem = await GetProblemAsync(problemId, ct);

        unitOfWork.ModuleProblems.Remove(problem);

        // A problem a learner has completed cannot be deleted: the restrictive foreign key
        // makes SaveChangesAsync throw a ConflictException (409).
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task ValidateAsync(ModuleProblemRequest request, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(request, ct);
        if (!result.IsValid)
            throw new FluentValidation.ValidationException(result.Errors);
    }

    private async Task EnsureModuleExistsAsync(Guid moduleId, CancellationToken ct)
    {
        _ = await unitOfWork.Modules.GetByIdAsync(moduleId, ct)
            ?? throw new NotFoundException($"Module with id '{moduleId}' was not found.");
    }

    private async Task<ModuleProblem> GetProblemAsync(Guid problemId, CancellationToken ct)
        => await unitOfWork.ModuleProblems.GetByIdAsync(problemId, ct)
            ?? throw new NotFoundException($"Module problem with id '{problemId}' was not found.");

    private async Task EnsureOrderIsFreeAsync(Guid moduleId, int order, Guid? excludeProblemId, CancellationToken ct)
    {
        if (await unitOfWork.ModuleProblems.OrderExistsAsync(moduleId, order, excludeProblemId, ct))
            throw new ConflictException($"Order {order} is already used by another problem in this module.");
    }

    private async Task EnsureGitHubTaskExistsAsync(ModuleProblemRequest request, CancellationToken ct)
    {
        if (request.Kind != ProblemKind.GitHubTask)
            return;

        var taskId = request.GitHubTaskId!.Value;
        if (await unitOfWork.GitHubTasks.GetByIdAsync(taskId, ct) is null)
            throw new TalebElm.Domain.Exceptions.ValidationException($"GitHub task '{taskId}' does not exist.");
    }

    private static void Apply(ModuleProblem problem, ModuleProblemRequest request)
    {
        problem.Title = request.Title;
        problem.Kind = request.Kind;
        problem.ExternalIdentifier = request.ExternalIdentifier;
        problem.GitHubTaskId = request.GitHubTaskId;
        problem.Order = request.Order;
        problem.IsRequired = request.IsRequired;
        problem.Rating = request.Rating;
    }

    private static AdminModuleProblemResponse ToResponse(ModuleProblem problem) => new(
        problem.Id,
        problem.ModuleId,
        problem.Title,
        problem.Kind,
        problem.ExternalIdentifier,
        problem.GitHubTaskId,
        problem.Order,
        problem.IsRequired,
        problem.Rating);
}
