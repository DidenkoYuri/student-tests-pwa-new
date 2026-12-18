using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<Attempt> Attempts => Set<Attempt>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<MobileSession> MobileSessions => Set<MobileSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Topic>().HasKey(x => x.Id);
        modelBuilder.Entity<Topic>().Property(x => x.Id).HasMaxLength(40);
        modelBuilder.Entity<Topic>().Property(x => x.IsActive).HasDefaultValue(true);
        modelBuilder.Entity<Topic>().HasMany(x => x.Questions).WithOne(x => x.Topic).HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Question>().Property(x => x.Options).HasColumnType("jsonb");
        modelBuilder.Entity<Question>().Property(x => x.CorrectAnswers).HasColumnType("jsonb");
        modelBuilder.Entity<Question>().Property(x => x.AcceptedTextAnswers).HasColumnType("jsonb");
        modelBuilder.Entity<Attempt>().HasIndex(x => x.CompletedAt);
        modelBuilder.Entity<Attempt>().HasOne(x => x.Topic).WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Attempt>().HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Attempt>().Property(x => x.AnswerDetails).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        modelBuilder.Entity<AppUser>().HasKey(x => x.Id);
        modelBuilder.Entity<AppUser>().Property(x => x.Login).HasMaxLength(80);
        modelBuilder.Entity<AppUser>().Property(x => x.Email).HasMaxLength(320);
        modelBuilder.Entity<AppUser>().Property(x => x.DisplayName).HasMaxLength(120);
        modelBuilder.Entity<AppUser>().Property(x => x.Role).HasMaxLength(20);
        modelBuilder.Entity<AppUser>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<AppUser>().HasIndex(x => x.Login).IsUnique();
        modelBuilder.Entity<MobileSession>().HasKey(x => x.Id);
        modelBuilder.Entity<MobileSession>().HasIndex(x => x.AccessHash).IsUnique();
        modelBuilder.Entity<MobileSession>().HasIndex(x => x.RefreshHash).IsUnique();
        modelBuilder.Entity<MobileSession>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
