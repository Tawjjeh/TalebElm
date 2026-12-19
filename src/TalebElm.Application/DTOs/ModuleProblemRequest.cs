using TalebElm.Domain.Enums;

namespace TalebElm.Application.DTOs;

/// <summary>
/// The data an admin supplies to create or update a module problem.
/// The module comes from the route, not the body.
/// </summary>
/// <param name="Title">Required, at most 150 characters.</param>
/// <param name="Kind">The problem kind.</param>
/// <param name="ExternalIdentifier">Required, at most 100 characters (for example <c>158B</c>, or a task slug).</param>
/// <param name="GitHubTaskId">Required for <c>GitHubTask</c> problems, and must be null for <c>CodeforcesProblem</c>.</param>
/// <param name="Order">Position inside the module, starting at 1. Must be unique within the module.</param>
/// <param name="IsRequired">Whether the problem blocks unlocking the next module. Defaults to true.</param>
/// <param name="Rating">The cached Codeforces rating, if any.</param>
public sealed record ModuleProblemRequest(
    string Title,
    ProblemKind Kind,
    string ExternalIdentifier,
    Guid? GitHubTaskId,
    int Order,
    bool IsRequired = true,
    int? Rating = null);
