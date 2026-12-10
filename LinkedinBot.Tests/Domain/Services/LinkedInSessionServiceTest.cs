using System.Text;
using System.Text.Json.Nodes;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using AppValidationException = LinkedinBot.DTO.Exceptions.ValidationException;

namespace LinkedinBot.Tests.Domain.Services;

public class LinkedInSessionServiceTest
{
    private const long USER_ID = 5;
    private static readonly long FUTURE = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();

    private readonly Mock<ILinkedInSessionRepository> _repository = new();
    private readonly UserDataProtector _protector = new(new EphemeralDataProtectionProvider());
    private readonly CurrentUserContext _currentUser = new();
    private LinkedInSession? _stored;

    public LinkedInSessionServiceTest()
    {
        _currentUser.SetUser(USER_ID);
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(() => _stored);
        _repository.Setup(r => r.InsertAsync(It.IsAny<LinkedInSession>()))
            .Callback<LinkedInSession>(s => { s.LinkedInSessionId = 1; s.UserId = USER_ID; _stored = s; })
            .Returns(Task.CompletedTask);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<LinkedInSession>())).Returns(Task.CompletedTask);
        _repository.Setup(r => r.DeleteAsync(It.IsAny<LinkedInSession>()))
            .Callback<LinkedInSession>(_ => _stored = null)
            .Returns(Task.CompletedTask);
    }

    private LinkedInSessionService CreateSut(IUserDataProtector? protector = null, ICurrentUserAccessor? currentUser = null) => new(
        _repository.Object, protector ?? _protector, currentUser ?? _currentUser, new LinkedInCredentialsInfoValidator(),
        NullLogger<LinkedInSessionService>.Instance);

    private static MemoryStream Body(string json) => new(Encoding.UTF8.GetBytes(json));

    private static string StorageState(long expires = 0, string extraCookies = "", string origins = "[]") =>
        $$"""
        {
          "cookies": [
            { "name": "li_at", "value": "AQEDAR-token", "domain": ".www.linkedin.com", "path": "/", "expires": {{(expires == 0 ? FUTURE : expires)}} },
            { "name": "JSESSIONID", "value": "ajax:1", "domain": "www.linkedin.com", "path": "/", "expires": -1 },
            { "name": "_ga", "value": "tracker", "domain": ".google.com", "path": "/", "expires": -1 }
            {{extraCookies}}
          ],
          "origins": {{origins}}
        }
        """;

    private LinkedInSession StoredWithCredentials(string email = "maria@example.com", string? storageState = "{}") =>
        _stored = new LinkedInSession
        {
            LinkedInSessionId = 1,
            UserId = USER_ID,
            EncryptedStorageState = storageState is null ? null : _protector.Protect(USER_ID, LinkedInSessionService.PURPOSE_STORAGE_STATE, storageState),
            CookieCount = storageState is null ? 0 : 2,
            EncryptedEmail = _protector.Protect(USER_ID, LinkedInSessionService.PURPOSE_EMAIL, email),
            EncryptedPassword = _protector.Protect(USER_ID, LinkedInSessionService.PURPOSE_PASSWORD, "s3cret"),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

    [Fact]
    public async Task SaveStorageStateAsync_ShouldKeepOnlyLinkedInData_Encrypted()
    {
        // Arrange
        var origins = """[{ "origin": "https://www.linkedin.com", "localStorage": [] }, { "origin": "https://evil.com", "localStorage": [] }, { "origin": "http://www.linkedin.com", "localStorage": [] }]""";

        // Act
        var info = await CreateSut().SaveStorageStateAsync(Body(StorageState(origins: origins)));

        // Assert
        Assert.True(info.HasStorageState);
        Assert.Equal(2, info.CookieCount);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(FUTURE).UtcDateTime, info.StorageStateExpiresAt);
        Assert.False(info.HasCredentials);
        Assert.DoesNotContain("AQEDAR", _stored!.EncryptedStorageState);

        var json = JsonNode.Parse(_protector.Unprotect(USER_ID, LinkedInSessionService.PURPOSE_STORAGE_STATE, _stored.EncryptedStorageState!))!;
        Assert.Equal(["li_at", "JSESSIONID"], json["cookies"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()));
        Assert.Equal("https://www.linkedin.com", Assert.Single(json["origins"]!.AsArray())!["origin"]!.GetValue<string>());
        _repository.Verify(r => r.InsertAsync(It.IsAny<LinkedInSession>()), Times.Once);
    }

    [Fact]
    public async Task SaveStorageStateAsync_ShouldReplaceTheExistingState_KeepingTheCredentials()
    {
        // Arrange
        StoredWithCredentials();

        // Act
        var info = await CreateSut().SaveStorageStateAsync(Body(StorageState()));

        // Assert
        Assert.True(info.HasCredentials);
        Assert.Equal(2, info.CookieCount);
        _repository.Verify(r => r.UpdateAsync(_stored!), Times.Once);
        _repository.Verify(r => r.InsertAsync(It.IsAny<LinkedInSession>()), Times.Never);
    }

    [Fact]
    public async Task SaveStorageStateAsync_ShouldStopReading_AsSoonAsTheBodyPassesTheLimit()
    {
        // Arrange: a chunked body (no length) that never ends
        var body = new EndlessStream();

        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().SaveStorageStateAsync(body));

        // Assert
        Assert.IsType<PayloadTooLargeException>(exception);
        Assert.True(body.BytesRead <= LinkedInSession.STORAGE_STATE_MAX_CHARACTERS + 16 * 1024);
        Assert.Null(_stored);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "origins": [] }""")]
    [InlineData("""{ "cookies": {} }""")]
    [InlineData("""{ "cookies": [] }""")]
    // Unexpected JSON types (the old GetValue<string>() turned these into a 500).
    [InlineData("""{ "cookies": [ { "name": "li_at", "value": 1, "domain": "www.linkedin.com" } ] }""")]
    [InlineData("""{ "cookies": [ { "name": "li_at", "value": "x", "domain": ["www.linkedin.com"] } ] }""")]
    [InlineData("""{ "cookies": [ 1, "a", null, { "name": "li_at", "value": "", "domain": "linkedin.com" } ] }""")]
    // li_at of another site.
    [InlineData("""{ "cookies": [ { "name": "li_at", "value": "x", "domain": "linkedin.com.evil.com" } ] }""")]
    public async Task SaveStorageStateAsync_ShouldAnswerBadRequest_ForInvalidStates(string json)
    {
        // Act
        var exception = await Record.ExceptionAsync(() => CreateSut().SaveStorageStateAsync(Body(json)));

        // Assert
        Assert.IsType<BadRequestException>(exception);
        Assert.Null(_stored);
    }

    [Fact]
    public async Task SaveStorageStateAsync_ShouldIgnoreOddOriginsAndExpiries()
    {
        // Arrange: duplicated keys, origins of the wrong type and an expiry beyond DateTime
        var json = """
            { "cookies": [ { "name": "li_at", "value": "x", "domain": "www.linkedin.com", "expires": 1e300, "domain": "www.linkedin.com" } ],
              "origins": [ 1, { "origin": 5 }, { "origin": "not a url" } ] }
            """;

        // Act
        var info = await CreateSut().SaveStorageStateAsync(Body(json));

        // Assert
        Assert.Equal(1, info.CookieCount);
        Assert.Null(info.StorageStateExpiresAt);
    }

    [Fact]
    public async Task SaveStorageStateAsync_ShouldRejectAnExpiredSession()
    {
        // Act
        var exception = await Record.ExceptionAsync(() =>
            CreateSut().SaveStorageStateAsync(Body(StorageState(expires: DateTimeOffset.UtcNow.AddDays(-1).ToUnixTimeSeconds()))));

        // Assert
        Assert.Equal(LinkedInSessionService.EXPIRED, Assert.IsType<BadRequestException>(exception).Message);
    }

    [Fact]
    public async Task SaveStorageStateAsync_ShouldRequireACurrentUser()
    {
        // Act (a scope without a user)
        var exception = await Record.ExceptionAsync(() =>
            CreateSut(currentUser: new CurrentUserContext()).SaveStorageStateAsync(Body(StorageState())));

        // Assert
        Assert.IsType<UnauthorizedException>(exception);
    }

    [Fact]
    public async Task SaveCredentialsAsync_ShouldStoreThemEncrypted_AndReturnOnlyAMaskedEmail()
    {
        // Act
        var info = await CreateSut().SaveCredentialsAsync(new LinkedInCredentialsInfo { Email = " maria@example.com ", Password = "s3cret" });

        // Assert
        Assert.True(info.HasCredentials);
        Assert.False(info.HasStorageState);
        Assert.Equal("ma***@example.com", info.MaskedEmail);
        Assert.DoesNotContain("maria", _stored!.EncryptedEmail);
        Assert.DoesNotContain("s3cret", _stored.EncryptedPassword);
        var credentials = await CreateSut().GetCredentialsAsync();
        Assert.Equal(new LinkedInCredentials("maria@example.com", "s3cret"), credentials);
    }

    [Fact]
    public async Task SaveCredentialsAsync_ShouldThrowValidation_ForInvalidInput()
    {
        // Act
        var exception = await Record.ExceptionAsync(() =>
            CreateSut().SaveCredentialsAsync(new LinkedInCredentialsInfo { Email = "maria", Password = "" }));

        // Assert
        var validation = Assert.IsType<AppValidationException>(exception);
        Assert.Contains("email", validation.Errors.Keys);
        Assert.Contains("password", validation.Errors.Keys);
        Assert.Null(_stored);
    }

    [Fact]
    public async Task GetAsync_ShouldThrowNotFound_WithoutASession()
    {
        Assert.IsType<NotFoundException>(await Record.ExceptionAsync(() => CreateSut().GetAsync()));
        Assert.IsType<NotFoundException>(await Record.ExceptionAsync(() => CreateSut().DeleteAsync()));
        Assert.IsType<NotFoundException>(await Record.ExceptionAsync(() => CreateSut().DeleteCredentialsAsync()));
        Assert.Null(await CreateSut().GetStorageStateAsync());
        Assert.Null(await CreateSut().GetCredentialsAsync());
    }

    [Fact]
    public async Task DeleteCredentialsAsync_ShouldKeepTheStorageState()
    {
        // Arrange
        StoredWithCredentials();

        // Act
        await CreateSut().DeleteCredentialsAsync();

        // Assert
        Assert.NotNull(_stored);
        Assert.Null(_stored!.EncryptedEmail);
        Assert.Null(_stored.EncryptedPassword);
        Assert.Equal("{}", await CreateSut().GetStorageStateAsync());
        _repository.Verify(r => r.UpdateAsync(It.IsAny<LinkedInSession>()), Times.Once);
    }

    [Fact]
    public async Task DeleteCredentialsAsync_ShouldDeleteTheSession_WhenNothingElseIsLeft()
    {
        // Arrange
        StoredWithCredentials(storageState: null);

        // Act
        await CreateSut().DeleteCredentialsAsync();

        // Assert
        Assert.Null(_stored);
    }

    [Fact]
    public async Task DeleteAsync_ShouldRemoveEverything()
    {
        // Arrange
        StoredWithCredentials();

        // Act
        await CreateSut().DeleteAsync();

        // Assert
        Assert.Null(_stored);
    }

    [Fact]
    public async Task Read_ShouldReturnNull_WhenAValueCanNoLongerBeDecrypted()
    {
        // Arrange (encrypted for another user: like a revoked/lost key or a value copied between users)
        StoredWithCredentials();
        _stored!.EncryptedEmail = _protector.Protect(USER_ID + 1, LinkedInSessionService.PURPOSE_EMAIL, "bob@example.com");

        // Act
        var info = await CreateSut().GetAsync();

        // Assert
        Assert.Null(info.MaskedEmail);
        Assert.Null(await CreateSut().GetCredentialsAsync());
    }

    [Fact]
    public async Task Read_ShouldReEncryptEveryField_WhenTheKeyRotated()
    {
        // Arrange: every value reads as "encrypted with an older key"
        StoredWithCredentials();
        var protector = new Mock<IUserDataProtector>();
        var requiresMigration = true;
        protector.Setup(p => p.Unprotect(USER_ID, It.IsAny<string>(), It.IsAny<string>(), out requiresMigration))
            .Returns("plain");
        protector.Setup(p => p.Protect(USER_ID, It.IsAny<string>(), "plain"))
            .Returns<long, string, string>((_, purpose, _) => $"new:{purpose}");

        // Act
        await CreateSut(protector.Object).GetStorageStateAsync();

        // Assert
        Assert.Equal($"new:{LinkedInSessionService.PURPOSE_STORAGE_STATE}", _stored!.EncryptedStorageState);
        Assert.Equal($"new:{LinkedInSessionService.PURPOSE_EMAIL}", _stored.EncryptedEmail);
        Assert.Equal($"new:{LinkedInSessionService.PURPOSE_PASSWORD}", _stored.EncryptedPassword);
        _repository.Verify(r => r.UpdateAsync(_stored), Times.Once);
    }

    [Fact]
    public async Task Read_ShouldNotSave_WhenNothingRotated()
    {
        // Arrange
        StoredWithCredentials();

        // Act
        await CreateSut().GetCredentialsAsync();

        // Assert
        _repository.Verify(r => r.UpdateAsync(It.IsAny<LinkedInSession>()), Times.Never);
    }

    [Theory]
    [InlineData("linkedin.com", true)]
    [InlineData("www.LinkedIn.com", true)]
    [InlineData("linkedin.com.evil.com", false)]
    [InlineData("evillinkedin.com", false)]
    public void IsLinkedInDomain_ShouldMatchOnlyLinkedInHosts(string host, bool expected)
    {
        Assert.Equal(expected, LinkedInSessionService.IsLinkedInDomain(host));
    }

    [Theory]
    [InlineData("maria@example.com", "ma***@example.com")]
    [InlineData("jo@example.com", "j***@example.com")]
    [InlineData("invalid", "***")]
    public void MaskEmail_ShouldHideMostOfTheName(string email, string expected)
    {
        Assert.Equal(expected, LinkedInSessionService.MaskEmail(email));
    }

    /// <summary>A body without end (like a chunked request that keeps sending).</summary>
    private sealed class EndlessStream : Stream
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)' ', offset, count);
            BytesRead += count;
            return count;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
