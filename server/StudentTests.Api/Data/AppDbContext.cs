using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<Attempt> Attempts => Set<Attempt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Topic>().HasKey(x => x.Id);
        modelBuilder.Entity<Topic>().Property(x => x.Id).HasMaxLength(40);
        modelBuilder.Entity<Topic>().HasMany(x => x.Questions).WithOne(x => x.Topic).HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Question>().Property(x => x.Options).HasColumnType("jsonb");
        modelBuilder.Entity<Question>().Property(x => x.CorrectAnswers).HasColumnType("jsonb");
        modelBuilder.Entity<Question>().Property(x => x.AcceptedTextAnswers).HasColumnType("jsonb");
        modelBuilder.Entity<Attempt>().HasIndex(x => x.CompletedAt);
    }
}
