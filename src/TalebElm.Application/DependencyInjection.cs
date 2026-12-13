using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Application.Options;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;

namespace TalebElm.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Stateless and thread-safe: a single shared instance is enough.
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddOptions<GitHubOAuthOptions>();
        services.AddSingleton<IGitHubOAuthStateStore, GitHubOAuthStateStore>();

        services.AddValidatorsFromAssemblyContaining<CreateTrackRequestValidator>();

        services.AddScoped<ITrackService, TrackService>();
        services.AddScoped<IModuleService, ModuleService>();
        services.AddScoped<ILessonService, LessonService>();
        services.AddScoped<ILessonResourceService, LessonResourceService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserProgressService, UserProgressService>();
        services.AddScoped<ITrackEnrollmentService, TrackEnrollmentService>();
        services.AddScoped<IResourceHubReadService, ResourceHubReadService>();
        services.AddScoped<IResourceHubAdminService, ResourceHubAdminService>();
        services.AddScoped<IResourceLinkHealthSweepService, ResourceLinkHealthSweepService>();
        services.AddScoped<ICodeforcesChallengeService, CodeforcesChallengeService>();
        services.AddScoped<IGitHubOAuthService, GitHubOAuthService>();
        services.AddScoped<IGitHubIntegrityChecker, GitHubIntegrityChecker>();
        services.AddScoped<IProgressionService, ProgressionService>();
        services.AddScoped<IGitHubTaskAdminService, GitHubTaskAdminService>();
        services.AddScoped<IModuleProblemService, ModuleProblemService>();
        services.AddScoped<IModuleProblemVerificationService, ModuleProblemVerificationService>();
        services.AddScoped<ITaskVerificationService, TaskVerificationService>();
        services.AddScoped<IProblemVerifier, ProblemVerifier>();

        return services;
    }
}
