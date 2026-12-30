using System.Security.Cryptography;
using System.Text.Json;
using FluentValidation;
using LinkedinBot.Domain.Saas.Extensions;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// The logged-in user's LinkedIn session. Storage state, e-mail and password are encrypted with
/// <see cref="IUserDataProtector"/> (purpose bound to the user and the field); a value encrypted with a rotated key is
/// encrypted again with the current key when read, together with the other fields of the session. Secrets are never
/// logged nor returned (constitution, Principles IV and V).
/// </summary>
public class LinkedInSessionService : ILinkedInSessionService
{
    public const string PURPOSE_STORAGE_STATE = "linkedin-session.storage-state";
    public const string PURPOSE_EMAIL = "linkedin-session.email";
    public const string PURPOSE_PASSWORD = "linkedin-session.password";

    public const string AUTH_COOKIE = "li_at";

    public const string NOT_FOUND = "LinkedIn session not found.";
    public const string CREDENTIALS_NOT_FOUND = "LinkedIn credentials not found.";
    public const string INVALID_STORAGE_STATE = "Expected a Playwright storage state: { \"cookies\": [...], \"origins\": [...] }.";
    public const string NO_AUTH_COOKIE = "The LinkedIn login cookie (li_at) was not found: log in to LinkedIn first.";
    public const string EXPIRED = "The LinkedIn session has already expired: log in to LinkedIn again.";
    public static readonly string TOO_LARGE =
        $"The storage state must be at most {LinkedInSession.STORAGE_STATE_MAX_CHARACTERS / 1024} KB.";

    private const int READ_CHUNK_BYTES = 16 * 1024;

    /// <summary>Largest Unix time DateTime accepts (9999-12-31T23:59:59Z).</summary>
    private const double MAX_UNIX_SECONDS = 253_402_300_799;

    private readonly ILinkedInSessionRepository _repository;
    private readonly IUserDataProtector _protector;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly IValidator<LinkedInCredentialsInfo> _validator;
    private readonly ILogger<LinkedInSessionService> _logger;
    private readonly IBotStateRepository _botStates;

    public LinkedInSessionService(
        ILinkedInSessionRepository repository,
        IUserDataProtector protector,
        ICurrentUserAccessor currentUser,
        IValidator<LinkedInCredentialsInfo> validator,
        IBotStateRepository botStates,
        ILogger<LinkedInSessionService> logger)
    {
        _botStates = botStates;
        _repository = repository;
        _protector = protector;
        _currentUser = currentUser;
        _validator = validator;
        _logger = logger;
    }

    public async Task<LinkedInSessionInfo> GetAsync() => await ToInfoAsync(await FindAsync());

    public async Task<LinkedInSessionInfo> SaveStorageStateAsync(Stream content, CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var json = await ReadLimitedAsync(content, LinkedInSession.STORAGE_STATE_MAX_CHARACTERS, cancellationToken);
        var state = FilterStorageState(json, DateTime.UtcNow);

        var (session, isNew) = await GetOrNewAsync(userId);
        session.EncryptedStorageState = _protector.Protect(userId, PURPOSE_STORAGE_STATE, state.Json);
        session.StorageStateExpiresAt = state.ExpiresAt;
        session.CookieCount = state.CookieCount;
        await SaveAsync(session, isNew);

        await ReconnectedAsync();
        _logger.LogInformation("User {UserId} saved a LinkedIn session ({Count} cookies).", userId, state.CookieCount);
        return await ToInfoAsync(session);
    }

    public async Task<LinkedInSessionInfo> SaveCredentialsAsync(LinkedInCredentialsInfo info)
    {
        await _validator.ValidateOrThrowAsync(info);
        var userId = RequireUser();

        var (session, isNew) = await GetOrNewAsync(userId);
        session.EncryptedEmail = _protector.Protect(userId, PURPOSE_EMAIL, info.Email.Trim());
        session.EncryptedPassword = _protector.Protect(userId, PURPOSE_PASSWORD, info.Password);
        await SaveAsync(session, isNew);

        await ReconnectedAsync();
        _logger.LogInformation("User {UserId} saved LinkedIn credentials.", userId);
        return await ToInfoAsync(session);
    }

    public async Task DeleteCredentialsAsync()
    {
        var session = await _repository.GetAsync();
        if (session is null || session.EncryptedEmail is null && session.EncryptedPassword is null)
            throw new NotFoundException(CREDENTIALS_NOT_FOUND);

        session.EncryptedEmail = null;
        session.EncryptedPassword = null;
        if (session.IsEmpty)
        {
            await _repository.DeleteAsync(session);
        }
        else
        {
            session.UpdatedAt = DateTime.UtcNow;
            await _repository.UpdateAsync(session);
        }

        _logger.LogInformation("User {UserId} deleted the LinkedIn credentials.", session.UserId);
    }

    public async Task DeleteAsync()
    {
        var session = await FindAsync();
        await _repository.DeleteAsync(session);
        _logger.LogInformation("User {UserId} disconnected the LinkedIn session.", session.UserId);
    }

    public async Task<LinkedInSessionVersion?> GetVersionAsync()
    {
        var session = await _repository.GetAsync();
        return session is null ? null : new LinkedInSessionVersion(session.LinkedInSessionId, session.UpdatedAt);
    }

    public async Task<bool> TryRefreshStorageStateAsync(
        LinkedInSessionVersion version, Stream content, CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var json = await ReadLimitedAsync(content, LinkedInSession.STORAGE_STATE_MAX_CHARACTERS, cancellationToken);
        var state = FilterStorageState(json, DateTime.UtcNow);

        var kept = await _repository.TryUpdateStorageStateAsync(
            version,
            _protector.Protect(userId, PURPOSE_STORAGE_STATE, state.Json),
            state.ExpiresAt,
            state.CookieCount);

        // Only the user id: never cookies, e-mail or password.
        if (kept)
            _logger.LogInformation("A bot run kept the refreshed LinkedIn cookies of user {UserId} ({Count} cookies).", userId, state.CookieCount);
        else
            _logger.LogInformation("The LinkedIn session of user {UserId} changed during a bot run: the refreshed cookies were discarded.", userId);
        return kept;
    }

    public async Task<string?> GetStorageStateAsync()
    {
        var session = await _repository.GetAsync();
        return session is null ? null : await ReadAsync(session, PURPOSE_STORAGE_STATE, session.EncryptedStorageState);
    }

    public async Task<LinkedInCredentials?> GetCredentialsAsync()
    {
        if (await _repository.GetAsync() is not { } session)
            return null;

        var email = await ReadAsync(session, PURPOSE_EMAIL, session.EncryptedEmail);
        var password = await ReadAsync(session, PURPOSE_PASSWORD, session.EncryptedPassword);
        return email is null || password is null ? null : new LinkedInCredentials(email, password);
    }

    private long RequireUser()
    {
        var userId = _currentUser.UserId;
        if (userId <= 0)
            throw new UnauthorizedException();
        return userId;
    }

    private async Task<LinkedInSession> FindAsync() =>
        await _repository.GetAsync() ?? throw new NotFoundException(NOT_FOUND);

    private async Task<(LinkedInSession Session, bool IsNew)> GetOrNewAsync(long userId)
    {
        if (await _repository.GetAsync() is { } existing)
            return (existing, false);
        return (new LinkedInSession { UserId = userId, CreatedAt = DateTime.UtcNow }, true);
    }

    private async Task SaveAsync(LinkedInSession session, bool isNew)
    {
        session.UpdatedAt = DateTime.UtcNow;
        if (isNew)
            await _repository.InsertAsync(session);
        else
            await _repository.UpdateAsync(session);
    }

    /// <summary>
    /// A new session or new credentials end a stop for lost access. Only after saving them: a run still using the old
    /// session cannot record the loss again (its session version no longer matches).
    /// </summary>
    private Task ReconnectedAsync() => _botStates.ClearAccessLostAsync(DateTime.UtcNow.TruncateToMicroseconds());

    private async Task<LinkedInSessionInfo> ToInfoAsync(LinkedInSession session)
    {
        var email = await ReadAsync(session, PURPOSE_EMAIL, session.EncryptedEmail);
        return new LinkedInSessionInfo
        {
            HasStorageState = session.EncryptedStorageState is not null,
            StorageStateExpiresAt = session.StorageStateExpiresAt,
            CookieCount = session.CookieCount,
            HasCredentials = session.EncryptedEmail is not null && session.EncryptedPassword is not null,
            MaskedEmail = email is null ? null : MaskEmail(email),
            UpdatedAt = session.UpdatedAt
        };
    }

    /// <summary>
    /// Decrypts a field. If it used a rotated key, every field of the session is encrypted again with the current key
    /// (so a rarely read field, like the password, is not left on a key that may later be revoked). Null when the value
    /// is missing or can no longer be decrypted (key revoked/lost or data tampered): the user must reconnect.
    /// </summary>
    private async Task<string?> ReadAsync(LinkedInSession session, string purpose, string? cipher)
    {
        if (cipher is null)
            return null;

        try
        {
            var plain = _protector.Unprotect(session.UserId, purpose, cipher, out var requiresMigration);
            if (requiresMigration)
                await ReEncryptAsync(session);
            return plain;
        }
        catch (CryptographicException)
        {
            _logger.LogWarning("Could not decrypt the LinkedIn session field {Field} of user {UserId}.", purpose, session.UserId);
            return null;
        }
    }

    private async Task ReEncryptAsync(LinkedInSession session)
    {
        var migrated = 0;
        session.EncryptedStorageState = ReEncrypt(session, PURPOSE_STORAGE_STATE, session.EncryptedStorageState, ref migrated);
        session.EncryptedEmail = ReEncrypt(session, PURPOSE_EMAIL, session.EncryptedEmail, ref migrated);
        session.EncryptedPassword = ReEncrypt(session, PURPOSE_PASSWORD, session.EncryptedPassword, ref migrated);
        if (migrated == 0)
            return;

        await _repository.UpdateAsync(session);
        _logger.LogInformation("Re-encrypted {Count} LinkedIn session field(s) of user {UserId} with the current key.",
            migrated, session.UserId);
    }

    private string? ReEncrypt(LinkedInSession session, string purpose, string? cipher, ref int migrated)
    {
        if (cipher is null)
            return null;
        try
        {
            var plain = _protector.Unprotect(session.UserId, purpose, cipher, out var requiresMigration);
            if (!requiresMigration)
                return cipher;
            migrated++;
            return _protector.Protect(session.UserId, purpose, plain);
        }
        catch (CryptographicException)
        {
            _logger.LogWarning("Could not re-encrypt the LinkedIn session field {Field} of user {UserId}.", purpose, session.UserId);
            return cipher;
        }
    }

    /// <summary>
    /// Reads at most <paramref name="maxBytes"/>: a chunked body (no Content-Length) is cut as soon as it passes the
    /// limit, so a large body never gets buffered.
    /// </summary>
    internal static async Task<byte[]> ReadLimitedAsync(Stream content, int maxBytes, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[READ_CHUNK_BYTES];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
                throw new PayloadTooLargeException(TOO_LARGE);
            buffer.Write(chunk, 0, read);
        }

        if (buffer.Length == 0)
            throw new BadRequestException(INVALID_STORAGE_STATE);
        return buffer.ToArray();
    }

    internal record FilteredStorageState(string Json, DateTime? ExpiresAt, int CookieCount);

    /// <summary>
    /// Keeps only *.linkedin.com cookies and https origins (data minimization) and requires a non-empty li_at.
    /// Values of an unexpected JSON type are ignored (never a 500).
    /// </summary>
    internal static FilteredStorageState FilterStorageState(byte[] json, DateTime now)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new BadRequestException(INVALID_STORAGE_STATE);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("cookies", out var cookies)
                || cookies.ValueKind != JsonValueKind.Array)
                throw new BadRequestException(INVALID_STORAGE_STATE);

            DateTime? expiresAt = null;
            var hasAuthCookie = false;
            var count = 0;

            using var output = new MemoryStream();
            using (var writer = new Utf8JsonWriter(output))
            {
                writer.WriteStartObject();
                writer.WriteStartArray("cookies");
                foreach (var cookie in cookies.EnumerateArray())
                {
                    if (cookie.ValueKind != JsonValueKind.Object)
                        continue;
                    var domain = StringOf(cookie, "domain")?.TrimStart('.');
                    var name = StringOf(cookie, "name");
                    var value = StringOf(cookie, "value");
                    if (domain is null || name is null || value is null || !IsLinkedInDomain(domain))
                        continue;

                    if (name == AUTH_COOKIE && value.Length > 0)
                    {
                        hasAuthCookie = true;
                        expiresAt = ExpiresOf(cookie);
                    }

                    cookie.WriteTo(writer);
                    count++;
                }
                writer.WriteEndArray();

                writer.WriteStartArray("origins");
                if (root.TryGetProperty("origins", out var origins) && origins.ValueKind == JsonValueKind.Array)
                {
                    foreach (var origin in origins.EnumerateArray())
                    {
                        if (origin.ValueKind == JsonValueKind.Object
                            && Uri.TryCreate(StringOf(origin, "origin"), UriKind.Absolute, out var uri)
                            && uri.Scheme == Uri.UriSchemeHttps
                            && IsLinkedInDomain(uri.Host))
                            origin.WriteTo(writer);
                    }
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            if (!hasAuthCookie)
                throw new BadRequestException(NO_AUTH_COOKIE);
            if (expiresAt is { } expiry && expiry <= now)
                throw new BadRequestException(EXPIRED);

            // The writer escapes non-ASCII, so the output can be longer than the input: check the stored size too.
            if (output.Length > LinkedInSession.STORAGE_STATE_MAX_CHARACTERS)
                throw new PayloadTooLargeException(TOO_LARGE);

            return new FilteredStorageState(System.Text.Encoding.UTF8.GetString(output.ToArray()), expiresAt, count);
        }
    }

    private static string? StringOf(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Playwright "expires": Unix seconds, -1 for a session cookie.</summary>
    private static DateTime? ExpiresOf(JsonElement cookie) =>
        cookie.TryGetProperty("expires", out var expires)
        && expires.ValueKind == JsonValueKind.Number
        && expires.TryGetDouble(out var seconds)
        && seconds is > 0 and <= MAX_UNIX_SECONDS
            ? DateTime.UnixEpoch.AddSeconds(Math.Floor(seconds))
            : null;

    internal static bool IsLinkedInDomain(string host) =>
        host.Equals("linkedin.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase);

    internal static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0)
            return "***";
        var name = email[..at];
        return (name.Length <= 2 ? name[..1] : name[..2]) + "***" + email[at..];
    }
}
