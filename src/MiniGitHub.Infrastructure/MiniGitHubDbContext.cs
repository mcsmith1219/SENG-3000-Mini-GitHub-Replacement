using Microsoft.EntityFrameworkCore;
using MiniGitHub.Domain;

namespace MiniGitHub.Infrastructure;

public sealed class MiniGitHubDbContext(DbContextOptions<MiniGitHubDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<Repository> Repositories => Set<Repository>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("Users", table =>
                table.HasCheckConstraint("CK_Users_Role", "\"Role\" IN ('Instructor', 'Student')"));
            user.HasKey(u => u.Id);
            user.Property(u => u.Name).IsRequired();
            user.Property(u => u.Role).HasConversion<string>().IsRequired();
        });
        modelBuilder.Entity<Submission>(submission =>
        {
            submission.HasKey(s => s.Id);
            submission.Property(s => s.RepositoryUrl).IsRequired();
            submission.HasOne<User>().WithMany().HasForeignKey(s => s.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            submission.HasOne(s => s.Assignment).WithMany().HasForeignKey(s => s.AssignmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Assignment>(assignment =>
        {
            assignment.HasKey(a => a.Id);
            assignment.Property(a => a.Title).IsRequired();
            assignment.Property(a => a.Description).IsRequired();
            assignment.HasOne<User>().WithMany().HasForeignKey(a => a.InstructorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Repository>(repository =>
        {
            repository.HasKey(r => r.Id);
            repository.HasIndex(r => new { r.StudentId, r.AssignmentId }).IsUnique();
            repository.HasOne<User>().WithMany().HasForeignKey(r => r.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            repository.HasOne<Assignment>().WithMany().HasForeignKey(r => r.AssignmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
