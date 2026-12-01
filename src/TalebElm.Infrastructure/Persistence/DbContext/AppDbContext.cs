
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TalebElm.Domain.Entities;


namespace TalebElm.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(BaseEntity).IsAssignableFrom(entityType.ClrType))
                continue;

            var entityBuilder = modelBuilder.Entity(entityType.ClrType);

            entityBuilder.HasKey(nameof(BaseEntity.Id));

            entityBuilder.Property(nameof(BaseEntity.CreatedAt))
                .HasConversion(new DateTimeOffsetToStringConverter())
                .IsRequired();
        }
    }
    public DbSet<User> Users => Set<User>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<ExamOption> ExamOptions => Set<ExamOption>();
    public DbSet<UserProgress> UserProgresses => Set<UserProgress>();
    public DbSet<Module> Modules => Set<Module>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<Track> Tracks => Set<Track>();
    public DbSet<TrackEnrollment> TrackEnrollments => Set<TrackEnrollment>();
    public DbSet<LessonResource> LessonResources => Set<LessonResource>();
    public DbSet<UserExternalAccount> UserExternalAccounts => Set<UserExternalAccount>();
    public DbSet<Technology> Technologies => Set<Technology>();
    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<CapstoneProject> CapstoneProjects => Set<CapstoneProject>();
    public DbSet<ProjectMilestone> ProjectMilestones => Set<ProjectMilestone>();
    public DbSet<UserProblemCompletion> UserProblemCompletions => Set<UserProblemCompletion>();
    public DbSet<GitHubTask> GitHubTasks => Set<GitHubTask>();
    public DbSet<TaskVersion> TaskVersions => Set<TaskVersion>();
    public DbSet<ModuleProblem> ModuleProblems => Set<ModuleProblem>();
    public DbSet<UserMilestoneProgress> UserMilestoneProgresses => Set<UserMilestoneProgress>();
}
