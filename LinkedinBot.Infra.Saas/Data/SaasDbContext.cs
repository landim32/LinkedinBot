using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LinkedinBot.Infra.Saas.Data;

/// <summary>
/// SaaS database (single database for every user), kept apart from the local bot's database: every table lives
/// in the "saas" schema with its own migrations history, so the Worker's tables are never touched.
///
/// Naming follows the constitution: snake_case tables/columns, bigint identity "{entity}_id" keys,
/// "{table}_pkey" / "fk_{parent}_{child}" constraints, ClientSetNull deletes, timestamps without time zone and
/// varchar with MaxLength. User-owned entities have a "user_id" and a global query filter by the current user;
/// IgnoreQueryFilters() only in the CloudWorker dispatcher (cross-user reads), never exposed by the API.
/// </summary>
public class SaasDbContext : DbContext
{
    public const string Schema = "saas";

    /// <summary>Partial index filter of the active bot runs (<see cref="BotRun.ActiveStatuses"/>).</summary>
    internal static readonly string ACTIVE_BOT_RUN_FILTER =
        $"status IN ({string.Join(", ", BotRun.ActiveStatuses.Select(s => (int)s))})";

    private readonly ICurrentUserAccessor _currentUser;

    public DbSet<User> Users { get; set; } = null!;

    /// <summary>Jobs per user (the local bot's job history, owned by a user).</summary>
    public DbSet<UserJob> UserJobs { get; set; } = null!;

    /// <summary>Status changes of the jobs (reason, score, date).</summary>
    public DbSet<JobStatusTransition> JobStatusTransitions { get; set; } = null!;

    /// <summary>Form questions the bot left unanswered on pending jobs.</summary>
    public DbSet<JobUnansweredQuestion> JobUnansweredQuestions { get; set; } = null!;

    /// <summary>Job searches per user (what the local bot reads from appsettings "JobSearch").</summary>
    public DbSet<SearchPreference> SearchPreferences { get; set; } = null!;

    /// <summary>Current resume per user (content encrypted, see <see cref="UserResume"/>).</summary>
    public DbSet<UserResume> Resumes { get; set; } = null!;

    /// <summary>LinkedIn session per user for the cloud bot (only ciphertext, see <see cref="LinkedInSession"/>).</summary>
    public DbSet<LinkedInSession> LinkedInSessions { get; set; } = null!;

    /// <summary>Cloud bot pause switch per user (no row = running).</summary>
    public DbSet<BotState> BotStates { get; set; } = null!;

    /// <summary>Cloud bot runs per user (one Hangfire job each; kept as history and dead-letter).</summary>
    public DbSet<BotRun> BotRuns { get; set; } = null!;

    /// <summary>Data Protection key ring (not user-owned; read by SaasDataProtectionKeyRepository).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    /// <summary>Evaluated per query, so each context instance filters by its own user.</summary>
    public long CurrentUserId => _currentUser.UserId;

    public SaasDbContext(DbContextOptions<SaasDbContext> options, ICurrentUserAccessor currentUser)
        : base(options)
    {
        _currentUser = currentUser;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Timestamps are stored in UTC in "timestamp without time zone" columns.
        configurationBuilder.Properties<DateTime>()
            .HaveColumnType("timestamp without time zone")
            .HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>()
            .HaveColumnType("timestamp without time zone")
            .HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(e => e.UserId).HasName("users_pkey");
            entity.Property(e => e.UserId).HasColumnName("user_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(User.NAME_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(User.EMAIL_MAX_LENGTH).IsRequired();
            entity.Property(e => e.PasswordHash).HasColumnName("password_hash").HasMaxLength(User.PASSWORD_HASH_MAX_LENGTH);
            entity.Property(e => e.IsActive).HasColumnName("is_active").HasDefaultValue(true).IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.HasIndex(e => e.Email).IsUnique().HasDatabaseName("ix_users_email");
        });

        modelBuilder.Entity<UserJob>(entity =>
        {
            entity.ToTable("user_jobs");
            entity.HasKey(e => e.UserJobId).HasName("user_jobs_pkey");
            entity.Property(e => e.UserJobId).HasColumnName("user_job_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.SearchPreferenceId).HasColumnName("search_preference_id");
            entity.Property(e => e.JobUrl).HasColumnName("job_url").HasMaxLength(UserJob.JOB_URL_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Title).HasColumnName("title").HasMaxLength(UserJob.TITLE_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Company).HasColumnName("company").HasMaxLength(UserJob.COMPANY_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Location).HasColumnName("location").HasMaxLength(UserJob.LOCATION_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(UserJob.DESCRIPTION_MAX_LENGTH);
            // integer, DEFAULT 1 (Found); EF always sends the value.
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(JobStatus.Found).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(UserJob.REASON_MAX_LENGTH);
            entity.Property(e => e.ConfidenceScore).HasColumnName("confidence_score");
            // DEFAULT false in the database; EF always sends the value (no sentinel problem with "false").
            entity.Property(e => e.ShouldApply).HasColumnName("should_apply").HasDefaultValue(false).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.AiMessage).HasColumnName("ai_message").HasMaxLength(UserJob.AI_MESSAGE_MAX_LENGTH);
            entity.Property(e => e.KeyMatchingSkills).HasColumnName("key_matching_skills").HasMaxLength(UserJob.SKILLS_MAX_LENGTH);
            entity.Property(e => e.MissingRequirements).HasColumnName("missing_requirements").HasMaxLength(UserJob.SKILLS_MAX_LENGTH);
            entity.Property(e => e.ExternalApplyUrl).HasColumnName("external_apply_url").HasMaxLength(ExternalApplyUrl.MAX_LENGTH);
            entity.Property(e => e.ProcessingAttempts).HasColumnName("processing_attempts").HasDefaultValue(0).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.PendingReasonCode).HasColumnName("pending_reason_code");
            entity.Property(e => e.PendingStep).HasColumnName("pending_step");
            entity.Property(e => e.DiscardUnconfirmed).HasColumnName("discard_unconfirmed").HasDefaultValue(false).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.FoundAt).HasColumnName("found_at").IsRequired();
            entity.Property(e => e.AnalyzedAt).HasColumnName("analyzed_at");
            entity.Property(e => e.AppliedAt).HasColumnName("applied_at");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_user_job")
                .OnDelete(DeleteBehavior.ClientSetNull);

            // Deleting a search keeps its jobs (history): the repository clears search_preference_id first.
            entity.HasOne<SearchPreference>()
                .WithMany()
                .HasForeignKey(e => e.SearchPreferenceId)
                .HasConstraintName("fk_search_preference_user_job")
                .OnDelete(DeleteBehavior.ClientSetNull);

            // The same job can be tracked by different users.
            entity.HasIndex(e => new { e.UserId, e.JobUrl }).IsUnique().HasDatabaseName("ix_user_jobs_user_id_job_url");
            // GET api/jobs: filter by status, most recently updated first.
            entity.HasIndex(e => new { e.UserId, e.Status, e.UpdatedAt }).HasDatabaseName("ix_user_jobs_user_id_status_updated_at");
            entity.HasIndex(e => e.SearchPreferenceId).HasDatabaseName("ix_user_jobs_search_preference_id");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<JobStatusTransition>(entity =>
        {
            entity.ToTable("job_status_transitions");
            entity.HasKey(e => e.JobStatusTransitionId).HasName("job_status_transitions_pkey");
            entity.Property(e => e.JobStatusTransitionId).HasColumnName("job_status_transition_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.UserJobId).HasColumnName("user_job_id").IsRequired();
            entity.Property(e => e.FromStatus).HasColumnName("from_status");
            entity.Property(e => e.ToStatus).HasColumnName("to_status").IsRequired();
            entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(UserJob.REASON_MAX_LENGTH);
            entity.Property(e => e.Score).HasColumnName("score");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_job_status_transition")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne<UserJob>()
                .WithMany()
                .HasForeignKey(e => e.UserJobId)
                .HasConstraintName("fk_user_job_job_status_transition")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.UserJobId, e.CreatedAt }).HasDatabaseName("ix_job_status_transitions_user_job_id_created_at");
            entity.HasIndex(e => e.UserId).HasDatabaseName("ix_job_status_transitions_user_id");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<JobUnansweredQuestion>(entity =>
        {
            entity.ToTable("job_unanswered_questions");
            entity.HasKey(e => e.JobUnansweredQuestionId).HasName("job_unanswered_questions_pkey");
            entity.Property(e => e.JobUnansweredQuestionId).HasColumnName("job_unanswered_question_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.UserJobId).HasColumnName("user_job_id").IsRequired();
            entity.Property(e => e.Position).HasColumnName("position").IsRequired();
            entity.Property(e => e.Question).HasColumnName("question").HasMaxLength(JobUnansweredQuestion.QUESTION_MAX_LENGTH).IsRequired();
            entity.Property(e => e.FieldType).HasColumnName("field_type").IsRequired();
            entity.Property(e => e.Options).HasColumnName("options").HasMaxLength(JobUnansweredQuestion.OPTIONS_MAX_LENGTH);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_job_unanswered_question")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasOne<UserJob>()
                .WithMany()
                .HasForeignKey(e => e.UserJobId)
                .HasConstraintName("fk_user_job_job_unanswered_question")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.UserJobId, e.Position }).IsUnique().HasDatabaseName("ix_job_unanswered_questions_user_job_id_position");
            entity.HasIndex(e => e.UserId).HasDatabaseName("ix_job_unanswered_questions_user_id");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<SearchPreference>(entity =>
        {
            entity.ToTable("search_preferences");
            entity.HasKey(e => e.SearchPreferenceId).HasName("search_preferences_pkey");
            entity.Property(e => e.SearchPreferenceId).HasColumnName("search_preference_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(SearchPreference.NAME_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Keywords).HasColumnName("keywords").HasMaxLength(SearchPreference.KEYWORDS_MAX_LENGTH).IsRequired();
            entity.Property(e => e.GeoId).HasColumnName("geo_id").HasMaxLength(SearchPreference.GEO_ID_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Distance).HasColumnName("distance").IsRequired();
            entity.Property(e => e.ExperienceLevel).HasColumnName("experience_level").HasMaxLength(SearchPreference.EXPERIENCE_LEVEL_MAX_LENGTH).IsRequired();
            entity.Property(e => e.RemoteFilter).HasColumnName("remote_filter").HasMaxLength(SearchPreference.REMOTE_FILTER_MAX_LENGTH).IsRequired();
            entity.Property(e => e.SalaryExpectation).HasColumnName("salary_expectation").IsRequired();
            entity.Property(e => e.SearchIntervalMinutes).HasColumnName("search_interval_minutes").IsRequired();
            entity.Property(e => e.CompatibilityThreshold).HasColumnName("compatibility_threshold").IsRequired();
            // DEFAULT true in the database; EF always sends the value (no sentinel problem with "false").
            entity.Property(e => e.Enabled).HasColumnName("enabled").HasDefaultValue(true).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.NextRunAt).HasColumnName("next_run_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_search_preference")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => e.UserId).HasDatabaseName("ix_search_preferences_user_id");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<UserResume>(entity =>
        {
            entity.ToTable("resumes");
            entity.HasKey(e => e.ResumeId).HasName("resumes_pkey");
            entity.Property(e => e.ResumeId).HasColumnName("resume_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.EncryptedFileName).HasColumnName("encrypted_file_name").HasMaxLength(UserResume.ENCRYPTED_FILE_NAME_MAX_LENGTH).IsRequired();
            entity.Property(e => e.StorageKey).HasColumnName("storage_key").HasMaxLength(UserResume.STORAGE_KEY_MAX_LENGTH).IsRequired();
            entity.Property(e => e.SizeBytes).HasColumnName("size_bytes").IsRequired();
            entity.Property(e => e.EncryptedExtractedText).HasColumnName("encrypted_extracted_text").HasMaxLength(UserResume.ENCRYPTED_EXTRACTED_TEXT_MAX_LENGTH).IsRequired();
            entity.Property(e => e.EncryptedMarkdown).HasColumnName("encrypted_markdown").HasMaxLength(UserResume.ENCRYPTED_MARKDOWN_MAX_LENGTH).IsRequired();
            // DEFAULT in the database; EF always sends the value (no sentinel problem with "false").
            entity.Property(e => e.MarkdownGeneratedByAi).HasColumnName("markdown_generated_by_ai").HasDefaultValue(true).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.MarkdownEditedByUser).HasColumnName("markdown_edited_by_user").HasDefaultValue(false).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_resume")
                .OnDelete(DeleteBehavior.ClientSetNull);

            // One current resume per user (a new upload replaces it).
            entity.HasIndex(e => e.UserId).IsUnique().HasDatabaseName("ix_resumes_user_id");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<LinkedInSession>(entity =>
        {
            entity.ToTable("linkedin_sessions");
            entity.HasKey(e => e.LinkedInSessionId).HasName("linkedin_sessions_pkey");
            entity.Property(e => e.LinkedInSessionId).HasColumnName("linkedin_session_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.EncryptedStorageState).HasColumnName("encrypted_storage_state").HasMaxLength(LinkedInSession.ENCRYPTED_STORAGE_STATE_MAX_LENGTH);
            entity.Property(e => e.StorageStateExpiresAt).HasColumnName("storage_state_expires_at");
            entity.Property(e => e.CookieCount).HasColumnName("cookie_count").IsRequired();
            entity.Property(e => e.EncryptedEmail).HasColumnName("encrypted_email").HasMaxLength(LinkedInSession.ENCRYPTED_EMAIL_MAX_LENGTH);
            entity.Property(e => e.EncryptedPassword).HasColumnName("encrypted_password").HasMaxLength(LinkedInSession.ENCRYPTED_PASSWORD_MAX_LENGTH);
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.Ignore(e => e.IsEmpty);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_linkedin_session")
                .OnDelete(DeleteBehavior.ClientSetNull);

            // One LinkedIn session per user.
            entity.HasIndex(e => e.UserId).IsUnique().HasDatabaseName("ix_linkedin_sessions_user_id");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<BotState>(entity =>
        {
            entity.ToTable("bot_states");
            entity.HasKey(e => e.BotStateId).HasName("bot_states_pkey");
            entity.Property(e => e.BotStateId).HasColumnName("bot_state_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            // DEFAULT false in the database; EF always sends the value (no sentinel problem with "false").
            entity.Property(e => e.Paused).HasColumnName("paused").HasDefaultValue(false).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.PausedAt).HasColumnName("paused_at");
            entity.Property(e => e.AccessLostAt).HasColumnName("access_lost_at");
            entity.Property(e => e.AccessLostReason).HasColumnName("access_lost_reason").HasConversion<int?>();
            entity.Property(e => e.UnconfirmedRuns).HasColumnName("unconfirmed_runs").HasDefaultValue(0).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.AccessRetryAt).HasColumnName("access_retry_at");
            entity.Ignore(e => e.IsStopped);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_bot_state")
                .OnDelete(DeleteBehavior.ClientSetNull);

            // One switch per user.
            entity.HasIndex(e => e.UserId).IsUnique().HasDatabaseName("ix_bot_states_user_id");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<BotRun>(entity =>
        {
            entity.ToTable("bot_runs");
            entity.HasKey(e => e.BotRunId).HasName("bot_runs_pkey");
            entity.Property(e => e.BotRunId).HasColumnName("bot_run_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(e => e.SearchPreferenceId).HasColumnName("search_preference_id");
            // integer, DEFAULT 1 (Queued); EF always sends the value.
            entity.Property(e => e.Status).HasColumnName("status").HasDefaultValue(BotRunStatus.Queued).ValueGeneratedNever().IsRequired();
            entity.Property(e => e.Attempts).HasColumnName("attempts").IsRequired();
            entity.Property(e => e.JobId).HasColumnName("job_id").HasMaxLength(BotRun.JOB_ID_MAX_LENGTH);
            entity.Property(e => e.Reason).HasColumnName("reason").HasMaxLength(BotRun.REASON_MAX_LENGTH);
            entity.Property(e => e.QueuedAt).HasColumnName("queued_at").IsRequired();
            entity.Property(e => e.StartedAt).HasColumnName("started_at");
            entity.Property(e => e.FinishedAt).HasColumnName("finished_at");
            entity.Ignore(e => e.IsActive);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .HasConstraintName("fk_user_bot_run")
                .OnDelete(DeleteBehavior.ClientSetNull);

            // Deleting a search keeps its runs (history): the repository clears search_preference_id first.
            entity.HasOne<SearchPreference>()
                .WithMany()
                .HasForeignKey(e => e.SearchPreferenceId)
                .HasConstraintName("fk_search_preference_bot_run")
                .OnDelete(DeleteBehavior.ClientSetNull);

            entity.HasIndex(e => new { e.UserId, e.QueuedAt }).HasDatabaseName("ix_bot_runs_user_id_queued_at");
            entity.HasIndex(e => e.SearchPreferenceId).HasDatabaseName("ix_bot_runs_search_preference_id");
            entity.HasIndex(e => e.Status).HasDatabaseName("ix_bot_runs_status");

            // At most one active run (Queued, Running, Retrying) per user, even with several dispatchers.
            entity.HasIndex(e => e.UserId).IsUnique()
                .HasFilter(ACTIVE_BOT_RUN_FILTER)
                .HasDatabaseName("ix_bot_runs_user_id_active");

            entity.HasQueryFilter(e => e.UserId == CurrentUserId);
        });

        modelBuilder.Entity<DataProtectionKey>(entity =>
        {
            entity.ToTable("data_protection_keys");
            entity.HasKey(e => e.DataProtectionKeyId).HasName("data_protection_keys_pkey");
            entity.Property(e => e.DataProtectionKeyId).HasColumnName("data_protection_key_id").UseIdentityAlwaysColumn();
            entity.Property(e => e.FriendlyName).HasColumnName("friendly_name").HasMaxLength(DataProtectionKey.FRIENDLY_NAME_MAX_LENGTH).IsRequired();
            entity.Property(e => e.Xml).HasColumnName("xml").HasMaxLength(DataProtectionKey.XML_MAX_LENGTH).IsRequired();
        });
    }

    /// <summary>Writes UTC (Unspecified kind, as Npgsql requires for "without time zone"); reads back as UTC.</summary>
    private sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(
                v => DateTime.SpecifyKind(v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v, DateTimeKind.Unspecified),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }
}
