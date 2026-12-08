using System.Security.Cryptography;
using System.Text;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Encrypts the current user's LinkedIn session with ASP.NET Data Protection. Protectors are bound to
/// purpose + user id + field, so a value copied to another user/field cannot be decrypted. Data protected
/// with an older key is re-encrypted with the current key when read (key rotation). Secrets are never logged.
/// </summary>
public class LinkedInSessionVault : ILinkedInSessionVault
{
    private const string Purpose = "LinkedinBot.LinkedInSession.v1";

    private readonly SaasDbContext _context;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly ILogger<LinkedInSessionVault> _logger;

    public LinkedInSessionVault(
        SaasDbContext context,
        ICurrentUserAccessor currentUser,
        IDataProtectionProvider dataProtection,
        ILogger<LinkedInSessionVault> logger)
    {
        _context = context;
        _currentUser = currentUser;
        _dataProtection = dataProtection;
        _logger = logger;
    }

    public async Task<LinkedInSessionStatus?> GetStatusAsync()
    {
        if (await FindAsync() is not { } session)
            return null;

        var email = await ReadAsync(session, nameof(LinkedInSession.EncryptedEmail));
        return new LinkedInSessionStatus(
            session.EncryptedStorageState is not null,
            session.StorageStateExpiresAt,
            session.CookieCount,
            session.EncryptedEmail is not null && session.EncryptedPassword is not null,
            email is null ? null : MaskEmail(email),
            session.UpdatedAt);
    }

    public async Task SaveStorageStateAsync(string storageStateJson, DateTime? expiresAt, int cookieCount)
    {
        var session = await GetOrCreateAsync();
        session.EncryptedStorageState = Protect(storageStateJson, nameof(LinkedInSession.EncryptedStorageState));
        session.StorageStateExpiresAt = expiresAt;
        session.CookieCount = cookieCount;
        session.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        _logger.LogInformation("User {UserId} saved a LinkedIn session ({Count} cookies).", session.UserId, cookieCount);
    }

    public async Task<string?> GetStorageStateAsync() =>
        await FindAsync() is { } session
            ? await ReadAsync(session, nameof(LinkedInSession.EncryptedStorageState))
            : null;

    public async Task SaveCredentialsAsync(LinkedInCredentials credentials)
    {
        var session = await GetOrCreateAsync();
        session.EncryptedEmail = Protect(credentials.Email, nameof(LinkedInSession.EncryptedEmail));
        session.EncryptedPassword = Protect(credentials.Password, nameof(LinkedInSession.EncryptedPassword));
        session.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        _logger.LogInformation("User {UserId} saved LinkedIn credentials.", session.UserId);
    }

    public async Task<LinkedInCredentials?> GetCredentialsAsync()
    {
        if (await FindAsync() is not { } session)
            return null;

        var email = await ReadAsync(session, nameof(LinkedInSession.EncryptedEmail));
        var password = await ReadAsync(session, nameof(LinkedInSession.EncryptedPassword));
        return email is null || password is null ? null : new LinkedInCredentials(email, password);
    }

    public async Task<bool> DeleteCredentialsAsync()
    {
        if (await FindAsync() is not { } session || session.EncryptedPassword is null && session.EncryptedEmail is null)
            return false;

        session.EncryptedEmail = null;
        session.EncryptedPassword = null;
        session.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        _logger.LogInformation("User {UserId} deleted LinkedIn credentials.", session.UserId);
        return true;
    }

    public async Task<bool> DeleteAsync()
    {
        if (await FindAsync() is not { } session)
            return false;

        _context.LinkedInSessions.Remove(session);
        await _context.SaveChangesAsync();
        _logger.LogInformation("User {UserId} disconnected the LinkedIn session.", session.UserId);
        return true;
    }

    // Tenant-filtered by the DbContext global query filter.
    private Task<LinkedInSession?> FindAsync() => _context.LinkedInSessions.FirstOrDefaultAsync();

    private async Task<LinkedInSession> GetOrCreateAsync()
    {
        if (_currentUser.UserId == Guid.Empty)
            throw new InvalidOperationException("No current user: a LinkedIn session must belong to a user.");

        if (await FindAsync() is { } existing)
            return existing;

        var session = new LinkedInSession
        {
            Id = Guid.NewGuid(),
            UserId = _currentUser.UserId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _context.LinkedInSessions.Add(session);
        return session;
    }

    private IPersistedDataProtector Protector(string field) =>
        (IPersistedDataProtector)_dataProtection.CreateProtector(Purpose, _currentUser.UserId.ToString(), field);

    private string Protect(string plain, string field) =>
        Convert.ToBase64String(Protector(field).Protect(Encoding.UTF8.GetBytes(plain)));

    /// <summary>Decrypts a field; re-encrypts it with the current key if it used an older one.</summary>
    private async Task<string?> ReadAsync(LinkedInSession session, string field)
    {
        var entry = _context.Entry(session).Property<string?>(field);
        if (entry.CurrentValue is not { } cipher)
            return null;

        try
        {
            var plainBytes = Protector(field).DangerousUnprotect(
                Convert.FromBase64String(cipher),
                ignoreRevocationErrors: false,
                out var requiresMigration,
                out _);
            var plain = Encoding.UTF8.GetString(plainBytes);

            if (requiresMigration)
                await ReEncryptAllAsync(session);

            return plain;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // Key revoked/lost or data tampered: the user must reconnect. The value itself is never logged.
            _logger.LogWarning("Could not decrypt LinkedIn session field {Field} of user {UserId}: {Error}",
                field, session.UserId, ex.Message);
            return null;
        }
    }

    private static readonly string[] EncryptedFields =
    [
        nameof(LinkedInSession.EncryptedStorageState),
        nameof(LinkedInSession.EncryptedEmail),
        nameof(LinkedInSession.EncryptedPassword)
    ];

    /// <summary>
    /// Key rotation: re-encrypts every field of the session with the current key at once, so a field that
    /// is rarely read (e.g. the password) is not left on an old key that may later be revoked.
    /// </summary>
    private async Task ReEncryptAllAsync(LinkedInSession session)
    {
        var migrated = 0;
        foreach (var field in EncryptedFields)
        {
            var entry = _context.Entry(session).Property<string?>(field);
            if (entry.CurrentValue is not { } cipher)
                continue;

            try
            {
                var plain = Protector(field).DangerousUnprotect(
                    Convert.FromBase64String(cipher), ignoreRevocationErrors: false, out var requiresMigration, out _);
                if (!requiresMigration)
                    continue;

                entry.CurrentValue = Protect(Encoding.UTF8.GetString(plain), field);
                migrated++;
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                _logger.LogWarning("Could not re-encrypt LinkedIn session field {Field} of user {UserId}: {Error}",
                    field, session.UserId, ex.Message);
            }
        }

        if (migrated > 0)
        {
            await _context.SaveChangesAsync();
            _logger.LogInformation("Re-encrypted {Count} LinkedIn session field(s) of user {UserId} with the current key.",
                migrated, session.UserId);
        }
    }

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0) return "***";
        var name = email[..at];
        return (name.Length <= 2 ? name[..1] : name[..2]) + "***" + email[at..];
    }
}
