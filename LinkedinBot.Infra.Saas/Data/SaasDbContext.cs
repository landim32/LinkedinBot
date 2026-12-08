using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Data;

/// <summary>
/// SaaS database (multi-tenant), kept apart from the local bot's database: every table lives in the
/// "saas" schema with its own migrations history, so the Worker's tables are never touched.
///
/// User-owned entities have a "UserId" and a global query filter by the current user (the local bot's
/// <see cref="JobHistoryEntry"/> is extended by the SaaS-only <see cref="UserJob"/>, which adds it). Use
/// IgnoreQueryFilters() only for deliberate cross-tenant access. Identity tables, refresh tokens and
/// data protection keys are infrastructure (not filtered).
/// </summary>
public class SaasDbContext : IdentityUserContext<User, Guid>, IDataProtectionKeyContext
{
    public const string Schema = "saas";
    public const string UserIdProperty = "UserId";

    private readonly ICurrentUserAccessor _currentUser;

    /// <summary>Jobs per user (the local bot's <see cref="JobHistoryEntry"/> extended by <see cref="UserJob"/>).</summary>
    public DbSet<UserJob> JobHistory { get; set; } = null!;
    public DbSet<JobStatusTransition> JobStatusTransitions { get; set; } = null!;
    public DbSet<RefreshToken> RefreshTokens { get; set; } = null!;
    public DbSet<SearchPreference> SearchPreferences { get; set; } = null!;
    public DbSet<UserResume> Resumes { get; set; } = null!;
    public DbSet<LinkedInSession> LinkedInSessions { get; set; } = null!;
    public DbSet<BotState> BotStates { get; set; } = null!;
    public DbSet<BotRun> BotRuns { get; set; } = null!;

    /// <summary>ASP.NET Data Protection keys (sign e-mail/reset tokens); shared by all API instances and restarts.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    /// <summary>Evaluated per query, so each context instance filters by its own user.</summary>
    public Guid CurrentUserId => _currentUser.UserId;

    public SaasDbContext(DbContextOptions<SaasDbContext> options, ICurrentUserAccessor currentUser)
        : base(options)
    {
        _currentUser = currentUser;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.Property(e => e.Email).IsRequired();
            entity.Property(e => e.Name).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();
        });

        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        modelBuilder.Entity<DataProtectionKey>().ToTable("data_protection_keys");

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TokenHash).IsRequired();
            entity.Property(e => e.Scope).IsRequired();
            entity.HasIndex(e => e.TokenHash).IsUnique();
            entity.HasIndex(e => e.UserId);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SearchPreference>(entity =>
        {
            entity.ToTable("search_preferences");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Keywords).IsRequired().HasMaxLength(200);
            entity.Property(e => e.GeoId).IsRequired().HasMaxLength(20);
            entity.Property(e => e.ExperienceLevel).IsRequired().HasMaxLength(20);
            entity.Property(e => e.RemoteFilter).IsRequired().HasMaxLength(10);
            entity.HasIndex(e => e.UserId);

            // Cloud bot dispatcher: enabled searches that are due.
            entity.HasIndex(e => new { e.Enabled, e.NextRunAt });

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<BotState>(entity =>
        {
            entity.ToTable("bot_states");
            entity.HasKey(e => e.UserId);

            entity.HasOne<User>()
                .WithOne()
                .HasForeignKey<BotState>(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<BotRun>(entity =>
        {
            entity.ToTable("bot_runs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.JobId).HasMaxLength(100);
            entity.Property(e => e.Error).HasMaxLength(500);
            entity.Ignore(e => e.IsActive);
            entity.HasIndex(e => new { e.UserId, e.QueuedAt });
            entity.HasIndex(e => e.Status);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<SearchPreference>()
                .WithMany()
                .HasForeignKey(e => e.SearchPreferenceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<UserResume>(entity =>
        {
            entity.ToTable("resumes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.FileName).IsRequired().HasMaxLength(255);
            entity.Property(e => e.StorageKey).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Sha256).IsRequired().HasMaxLength(64);
            entity.Property(e => e.ExtractedText).IsRequired();
            entity.Property(e => e.Markdown).IsRequired();

            // One current resume per user (a new upload replaces it).
            entity.HasIndex(e => e.UserId).IsUnique();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<LinkedInSession>(entity =>
        {
            // Only ciphertext is stored (see LinkedInSessionVault).
            entity.ToTable("linkedin_sessions");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.UserId).IsUnique();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        // Only the derived UserJob is mapped (the local bot's JobHistoryEntry stays unchanged and is not an entity
        // here), so the table has no discriminator. Its string Status is replaced by the JobStatus enum, stored in
        // the same "Status" column.
        modelBuilder.Entity<UserJob>(entity =>
        {
            entity.ToTable("job_history");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.JobUrl).IsRequired();
            entity.Property(e => e.Title).IsRequired();
            entity.Property(e => e.Company).IsRequired();
            entity.Property(e => e.Location).IsRequired();
            entity.Property(e => e.AnalyzedAt).IsRequired();

            entity.Ignore(e => e.Status);
            entity.Property(e => e.JobStatus)
                .HasColumnName("Status")
                .HasConversion<string>()
                .IsRequired()
                .UsePropertyAccessMode(PropertyAccessMode.Property); // keeps the inherited Status string in sync

            entity.Property(e => e.UserId).HasColumnName(UserIdProperty).IsRequired();
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<SearchPreference>()
                .WithMany()
                .HasForeignKey(e => e.SearchPreferenceId)
                .OnDelete(DeleteBehavior.SetNull);

            // The same job can be tracked by different users.
            entity.HasIndex(e => new { e.UserId, e.JobUrl }).IsUnique();
            entity.HasIndex(e => new { e.UserId, e.JobStatus });

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<JobStatusTransition>(entity =>
        {
            entity.ToTable("job_status_transitions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.FromStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.ToStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(e => e.Reason).HasMaxLength(1000);
            entity.HasIndex(e => e.JobId);

            entity.HasOne<UserJob>()
                .WithMany()
                .HasForeignKey(e => e.JobId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });
    }
}
