using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TalebElm.Domain.Entities;

namespace TalebElm.Infrastructure.Persistence.Configurations;

public class UserMilestoneProgressConfiguration : IEntityTypeConfiguration<UserMilestoneProgress>
{
    public void Configure(EntityTypeBuilder<UserMilestoneProgress> builder)
    {
        builder.ToTable("UserMilestoneProgresses");

        builder.Property(p => p.RepositoryUrl).HasMaxLength(500);
        builder.Property(p => p.HeadCommitSha).HasMaxLength(40);

        builder.HasIndex(p => new { p.UserId, p.MilestoneId }).IsUnique();

        builder.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.Milestone)
            .WithMany()
            .HasForeignKey(p => p.MilestoneId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
