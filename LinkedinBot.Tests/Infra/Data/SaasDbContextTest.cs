using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LinkedinBot.Tests.Infra.Data;

public class SaasDbContextTest
{
    /// <summary>Model as built for PostgreSQL (no connection is opened).</summary>
    private static IModel BuildPostgresModel()
    {
        var options = new DbContextOptionsBuilder<SaasDbContext>()
            .UseNpgsql("Host=localhost;Database=unused")
            .Options;
        using var context = new SaasDbContext(options, new CurrentUserContext());
        return context.GetService<IDesignTimeModel>().Model;
    }

    [Fact]
    public void Model_ShouldUseSnakeCaseNamesInSaasSchema()
    {
        // Arrange
        var model = BuildPostgresModel();

        // Act
        var entities = model.GetEntityTypes().ToList();

        // Assert
        Assert.NotEmpty(entities);
        foreach (var entity in entities)
        {
            Assert.Equal(SaasDbContext.Schema, entity.GetSchema());
            Assert.Matches("^[a-z_]+$", entity.GetTableName());
            var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            foreach (var property in entity.GetProperties())
                Assert.Matches("^[a-z_]+$", property.GetColumnName(table));
        }
    }

    [Theory]
    [InlineData(typeof(User), "users", "user_id", "users_pkey")]
    [InlineData(typeof(UserJob), "user_jobs", "user_job_id", "user_jobs_pkey")]
    [InlineData(typeof(JobStatusTransition), "job_status_transitions", "job_status_transition_id", "job_status_transitions_pkey")]
    [InlineData(typeof(SearchPreference), "search_preferences", "search_preference_id", "search_preferences_pkey")]
    [InlineData(typeof(UserResume), "resumes", "resume_id", "resumes_pkey")]
    [InlineData(typeof(LinkedInSession), "linkedin_sessions", "linkedin_session_id", "linkedin_sessions_pkey")]
    [InlineData(typeof(DataProtectionKey), "data_protection_keys", "data_protection_key_id", "data_protection_keys_pkey")]
    [InlineData(typeof(BotState), "bot_states", "bot_state_id", "bot_states_pkey")]
    [InlineData(typeof(BotRun), "bot_runs", "bot_run_id", "bot_runs_pkey")]
    [InlineData(typeof(JobUnansweredQuestion), "job_unanswered_questions", "job_unanswered_question_id", "job_unanswered_questions_pkey")]
    public void Model_ShouldUseBigintIdentityPrimaryKeys(Type type, string table, string column, string constraint)
    {
        // Arrange
        var entity = BuildPostgresModel().FindEntityType(type)!;
        var key = entity.FindPrimaryKey()!;
        var property = Assert.Single(key.Properties);
        var store = StoreObjectIdentifier.Table(table, SaasDbContext.Schema);

        // Assert
        Assert.Equal(table, entity.GetTableName());
        Assert.Equal(column, property.GetColumnName(store));
        Assert.Equal("bigint", property.GetColumnType());
        Assert.Equal(constraint, key.GetName());
        Assert.Equal(ValueGenerated.OnAdd, property.ValueGenerated);
    }

    [Fact]
    public void Model_ShouldNeverCascadeDeletes()
    {
        // Arrange
        var foreignKeys = BuildPostgresModel().GetEntityTypes().SelectMany(e => e.GetForeignKeys()).ToList();

        // Assert
        Assert.NotEmpty(foreignKeys);
        Assert.All(foreignKeys, fk => Assert.Equal(DeleteBehavior.ClientSetNull, fk.DeleteBehavior));
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_user_job");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_search_preference");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_resume");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_linkedin_session");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_bot_state");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_bot_run");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_search_preference_bot_run");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_search_preference_user_job");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_job_status_transition");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_job_job_status_transition");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_job_unanswered_question");
        Assert.Contains(foreignKeys, fk => fk.GetConstraintName() == "fk_user_job_job_unanswered_question");
    }

    [Fact]
    public void Model_ShouldUseTimestampsWithoutTimeZoneAndBoundedStrings()
    {
        // Arrange
        var properties = BuildPostgresModel().GetEntityTypes().SelectMany(e => e.GetProperties()).ToList();

        // Assert
        Assert.All(properties.Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)),
            p => Assert.Equal("timestamp without time zone", p.GetColumnType()));
        Assert.All(properties.Where(p => p.ClrType == typeof(string)),
            p => Assert.NotNull(p.GetMaxLength()));
    }

    [Fact]
    public void Model_ShouldStoreJobStatusesAsInteger_DefaultingToFound()
    {
        // Arrange
        var model = BuildPostgresModel();
        var status = model.FindEntityType(typeof(UserJob))!.FindProperty(nameof(UserJob.Status))!;
        var transition = model.FindEntityType(typeof(JobStatusTransition))!;

        // Assert
        Assert.Equal("integer", status.GetColumnType());
        Assert.Equal(JobStatus.Found, status.GetDefaultValue());
        Assert.Equal(ValueGenerated.Never, status.ValueGenerated);
        Assert.Equal("integer", transition.FindProperty(nameof(JobStatusTransition.FromStatus))!.GetColumnType());
        Assert.Equal("integer", transition.FindProperty(nameof(JobStatusTransition.ToStatus))!.GetColumnType());
    }

    [Theory]
    [InlineData(typeof(UserJob), "user_jobs")]
    [InlineData(typeof(JobStatusTransition), "job_status_transitions")]
    [InlineData(typeof(SearchPreference), "search_preferences")]
    [InlineData(typeof(UserResume), "resumes")]
    [InlineData(typeof(LinkedInSession), "linkedin_sessions")]
    [InlineData(typeof(BotState), "bot_states")]
    [InlineData(typeof(BotRun), "bot_runs")]
    [InlineData(typeof(JobUnansweredQuestion), "job_unanswered_questions")]
    public void Model_ShouldHaveUserIdAndQueryFilterOnUserOwnedEntities(Type type, string table)
    {
        // Arrange
        var entity = BuildPostgresModel().FindEntityType(type)!;
        var store = StoreObjectIdentifier.Table(table, SaasDbContext.Schema);

        // Assert
        Assert.Equal("user_id", entity.FindProperty("UserId")!.GetColumnName(store));
        Assert.NotNull(entity.GetQueryFilter());
    }

    [Fact]
    public void Model_ShouldDefaultSearchPreferenceEnabledToTrue_ButAlwaysSendTheValue()
    {
        // Arrange
        var enabled = BuildPostgresModel().FindEntityType(typeof(SearchPreference))!.FindProperty(nameof(SearchPreference.Enabled))!;

        // Assert
        Assert.Equal("boolean", enabled.GetColumnType());
        Assert.Equal(true, enabled.GetDefaultValue());
        Assert.Equal(ValueGenerated.Never, enabled.ValueGenerated);
    }

    [Theory]
    [InlineData(nameof(UserResume.MarkdownGeneratedByAi), true)]
    [InlineData(nameof(UserResume.MarkdownEditedByUser), false)]
    public void Model_ShouldDefaultResumeBooleans_ButAlwaysSendTheValue(string name, bool expected)
    {
        // Arrange
        var property = BuildPostgresModel().FindEntityType(typeof(UserResume))!.FindProperty(name)!;

        // Assert
        Assert.Equal("boolean", property.GetColumnType());
        Assert.Equal(expected, property.GetDefaultValue());
        Assert.Equal(ValueGenerated.Never, property.ValueGenerated);
    }

    [Fact]
    public void Model_ShouldAllowOneResumePerUser()
    {
        // Arrange
        var index = BuildPostgresModel().FindEntityType(typeof(UserResume))!.GetIndexes()
            .Single(i => i.Properties.Single().Name == nameof(UserResume.UserId));

        // Assert
        Assert.True(index.IsUnique);
        Assert.Equal("ix_resumes_user_id", index.GetDatabaseName());
    }

    [Fact]
    public void QueryFilter_ShouldReturnOnlyRowsOfTheCurrentUser()
    {
        // Arrange
        using var database = new SaasTestDatabase();
        var alice = database.AddUser("alice@example.com");
        var bob = database.AddUser("bob@example.com");
        using (var context = database.CreateContext(0))
        {
            context.UserJobs.Add(NewJob(alice, "https://jobs/1"));
            context.UserJobs.Add(NewJob(bob, "https://jobs/2"));
            context.SaveChanges();
        }

        // Act
        using var aliceContext = database.CreateContext(alice);
        using var anonymousContext = database.CreateContext(0);
        var aliceJobs = aliceContext.UserJobs.ToList();
        var anonymousJobs = anonymousContext.UserJobs.ToList();

        // Assert
        var job = Assert.Single(aliceJobs);
        Assert.Equal(alice, job.UserId);
        Assert.Empty(anonymousJobs);
    }

    [Fact]
    public void SaveChanges_ShouldAllowSameJobForDifferentUsersButNotTwiceForOneUser()
    {
        // Arrange
        using var database = new SaasTestDatabase();
        var alice = database.AddUser("alice@example.com");
        var bob = database.AddUser("bob@example.com");
        using var context = database.CreateContext(0);
        context.UserJobs.Add(NewJob(alice, "https://jobs/1"));
        context.UserJobs.Add(NewJob(bob, "https://jobs/1"));
        context.SaveChanges();

        // Act
        context.UserJobs.Add(NewJob(alice, "https://jobs/1"));
        var exception = Record.Exception(() => context.SaveChanges());

        // Assert
        Assert.IsType<DbUpdateException>(exception);
    }

    [Fact]
    public void SaveChanges_ShouldRejectDuplicateEmail()
    {
        // Arrange
        using var database = new SaasTestDatabase();
        database.AddUser("alice@example.com");

        // Act
        var exception = Record.Exception(() => database.AddUser("alice@example.com"));

        // Assert
        Assert.IsType<DbUpdateException>(exception);
    }

    [Fact]
    public void DateTimes_ShouldRoundTripAsUtc()
    {
        // Arrange
        using var database = new SaasTestDatabase();
        var alice = database.AddUser("alice@example.com");
        var analyzedAt = new DateTime(2026, 12, 10, 15, 30, 0, DateTimeKind.Utc);
        using (var context = database.CreateContext(0))
        {
            var job = NewJob(alice, "https://jobs/1");
            job.AnalyzedAt = analyzedAt;
            context.UserJobs.Add(job);
            context.SaveChanges();
        }

        // Act
        using var aliceContext = database.CreateContext(alice);
        var stored = aliceContext.UserJobs.AsNoTracking().Single();

        // Assert
        Assert.Equal(DateTimeKind.Utc, stored.AnalyzedAt!.Value.Kind);
        Assert.Equal(analyzedAt, stored.AnalyzedAt);
    }

    private static UserJob NewJob(long userId, string url) => new()
    {
        UserId = userId,
        JobUrl = url,
        Title = "Dev",
        Company = "ACME",
        Location = "Remote",
        Status = JobStatus.Applied,
        FoundAt = DateTime.UtcNow,
        AnalyzedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    [Fact]
    public void Model_ShouldAllowOneLinkedInSessionPerUser_StoringOnlyEncryptedSecrets()
    {
        // Arrange
        var entity = BuildPostgresModel().FindEntityType(typeof(LinkedInSession))!;
        var index = entity.GetIndexes().Single(i => i.Properties.Single().Name == nameof(LinkedInSession.UserId));
        var store = StoreObjectIdentifier.Table("linkedin_sessions", SaasDbContext.Schema);
        var secretColumns = entity.GetProperties().Where(p => p.ClrType == typeof(string))
            .Select(p => p.GetColumnName(store)).ToList();

        // Assert
        Assert.True(index.IsUnique);
        Assert.Equal("ix_linkedin_sessions_user_id", index.GetDatabaseName());
        Assert.Equal(["encrypted_email", "encrypted_password", "encrypted_storage_state"], secretColumns.Order());
        Assert.Null(entity.FindProperty(nameof(LinkedInSession.IsEmpty)));
    }

    [Fact]
    public void Model_ShouldStoreBotRunStatusAsIntegerDefaultingToQueued()
    {
        // Arrange
        var status = BuildPostgresModel().FindEntityType(typeof(BotRun))!.FindProperty(nameof(BotRun.Status))!;

        // Assert
        Assert.Equal("integer", status.GetColumnType());
        Assert.Equal(BotRunStatus.Queued, status.GetDefaultValue());
        Assert.Equal(1, (int)BotRunStatus.Queued);
        Assert.Equal(ValueGenerated.Never, status.ValueGenerated);
        Assert.Null(BuildPostgresModel().FindEntityType(typeof(BotRun))!.FindProperty(nameof(BotRun.IsActive)));
    }

    [Fact]
    public void Model_ShouldMapTheAccessLossOfTheBotState()
    {
        // Arrange
        var entity = BuildPostgresModel().FindEntityType(typeof(BotState))!;
        string Column(string property) =>
            $"{entity.FindProperty(property)!.GetColumnName()} {entity.FindProperty(property)!.GetColumnType()}";

        // Assert
        Assert.Equal("access_lost_at timestamp without time zone", Column(nameof(BotState.AccessLostAt)));
        Assert.Equal("access_lost_reason integer", Column(nameof(BotState.AccessLostReason)));
        Assert.Equal("access_retry_at timestamp without time zone", Column(nameof(BotState.AccessRetryAt)));
        Assert.Equal("unconfirmed_runs integer", Column(nameof(BotState.UnconfirmedRuns)));
        Assert.Equal(0, entity.FindProperty(nameof(BotState.UnconfirmedRuns))!.GetDefaultValue());
        Assert.Null(entity.FindProperty(nameof(BotState.IsStopped)));
    }

    [Fact]
    public void Model_ShouldDefaultBotStatePausedToFalse_ButAlwaysSendTheValue()
    {
        // Arrange
        var entity = BuildPostgresModel().FindEntityType(typeof(BotState))!;
        var paused = entity.FindProperty(nameof(BotState.Paused))!;
        var index = entity.GetIndexes().Single(i => i.Properties.Single().Name == nameof(BotState.UserId));

        // Assert
        Assert.Equal("boolean", paused.GetColumnType());
        Assert.Equal(false, paused.GetDefaultValue());
        Assert.Equal(ValueGenerated.Never, paused.ValueGenerated);
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Model_ShouldAllowOneActiveBotRunPerUser()
    {
        // Arrange
        var index = BuildPostgresModel().FindEntityType(typeof(BotRun))!.GetIndexes()
            .Single(i => i.GetDatabaseName() == "ix_bot_runs_user_id_active");

        // Assert
        Assert.True(index.IsUnique);
        Assert.Equal([nameof(BotRun.UserId)], index.Properties.Select(p => p.Name));
        Assert.Equal("status IN (1, 2, 3)", index.GetFilter());
    }

    [Fact]
    public void Model_ShouldStoreThePendingDetailsAndTheUnansweredQuestions()
    {
        // Arrange
        var model = BuildPostgresModel();
        var job = model.FindEntityType(typeof(UserJob))!;
        var question = model.FindEntityType(typeof(JobUnansweredQuestion))!;
        var store = StoreObjectIdentifier.Table("user_jobs", SaasDbContext.Schema);

        // Assert
        var code = job.FindProperty(nameof(UserJob.PendingReasonCode))!;
        Assert.Equal(("pending_reason_code", "integer", true), (code.GetColumnName(store), code.GetColumnType(), code.IsNullable));
        Assert.Equal("pending_step", job.FindProperty(nameof(UserJob.PendingStep))!.GetColumnName(store));
        var discard = job.FindProperty(nameof(UserJob.DiscardUnconfirmed))!;
        Assert.Equal(("discard_unconfirmed", false), (discard.GetColumnName(store), (bool)discard.GetDefaultValue()!));
        Assert.Equal(JobUnansweredQuestion.QUESTION_MAX_LENGTH, question.FindProperty(nameof(JobUnansweredQuestion.Question))!.GetMaxLength());
        Assert.Equal("integer", question.FindProperty(nameof(JobUnansweredQuestion.FieldType))!.GetColumnType());
        var index = question.GetIndexes().Single(i => i.GetDatabaseName() == "ix_job_unanswered_questions_user_job_id_position");
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Model_ShouldStoreTheExternalApplyUrl()
    {
        var job = BuildPostgresModel().FindEntityType(typeof(UserJob))!;
        var url = job.FindProperty(nameof(UserJob.ExternalApplyUrl))!;

        Assert.Equal(("external_apply_url", "character varying(2048)", true),
            (url.GetColumnName(StoreObjectIdentifier.Table("user_jobs", SaasDbContext.Schema)), url.GetColumnType(), url.IsNullable));
    }
}
