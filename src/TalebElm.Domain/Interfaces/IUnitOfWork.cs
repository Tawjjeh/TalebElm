namespace TalebElm.Domain.Interfaces;

public interface IUnitOfWork
{
    IUserRepository Users { get; }
    ITrackRepository Tracks { get; }
    IModuleRepository Modules { get; }
    ILessonRepository Lessons { get; }
    IExamRepository Exams { get; }
    IUserProgressRepository UserProgresses { get; }
    ITrackEnrollmentRepository TrackEnrollments { get; }
    ILessonResourceRepository LessonResources { get; }
    ITechnologyRepository Technologies { get; }
    IResourceRepository Resources { get; }
    IUserExternalAccountRepository UserExternalAccounts { get; }
    IModuleProblemRepository ModuleProblems { get; }
    IUserProblemCompletionRepository UserProblemCompletions { get; }
    IUserMilestoneProgressRepository UserMilestoneProgresses { get; }
    IProjectMilestoneRepository ProjectMilestones { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
