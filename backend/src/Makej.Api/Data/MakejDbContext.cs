using Makej.Api.Models;
using Makej.Api.Models.AiProposals;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Makej.Api.Data;

public class MakejDbContext(DbContextOptions<MakejDbContext> options) : IdentityUserContext<IdentityUser<Guid>, Guid>(options)
{
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobTask> JobTasks => Set<JobTask>();
    public DbSet<CrewMember> CrewMembers => Set<CrewMember>();
    public DbSet<AiProposal> AiProposals => Set<AiProposal>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        // Entity configuration
        modelBuilder.Entity<Job>()
            .HasMany(job => job.JobTasks)
            .WithOne()
            .HasForeignKey(task => task.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Job>()
            .Property(job => job.Name)
            .IsRequired()
            .HasMaxLength(100);

        modelBuilder.Entity<Job>()
            .Property(job => job.Description)
            .HasMaxLength(1000);

        modelBuilder.Entity<JobTask>()
            .Property(jobTask => jobTask.Name)
            .IsRequired()
            .HasMaxLength(200);

        modelBuilder.Entity<Job>()
            .Navigation(job => job.JobTasks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        modelBuilder.Entity<JobTask>()
            .HasOne<CrewMember>()
            .WithMany()
            .HasForeignKey(task => task.AssigneeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CrewMember>()
            .Property(crewMember => crewMember.Name)
            .IsRequired()
            .HasMaxLength(100);

        modelBuilder.Entity<CrewMember>()
            .Property(crewMember => crewMember.Nickname)
            .HasMaxLength(50);

        modelBuilder.Entity<AiProposal>()
            .Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(100);

        modelBuilder.Entity<AiProposal>()
            .Property(p => p.Description)
            .HasMaxLength(1000);

        modelBuilder.Entity<AiProposal>()
            .Property(p => p.Status)
            .IsConcurrencyToken();
    }
}