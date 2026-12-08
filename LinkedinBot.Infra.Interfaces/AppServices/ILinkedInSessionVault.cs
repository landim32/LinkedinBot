using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS: encrypted storage of the current user's LinkedIn session. Encrypts on write, decrypts on read
/// and re-encrypts with the newest key when data was protected with an older (rotated) key.
/// </summary>
public interface ILinkedInSessionVault
{
    Task<LinkedInSessionStatus?> GetStatusAsync();

    /// <summary>Saves a Playwright storage state (JSON), already validated/filtered to LinkedIn cookies.</summary>
    Task SaveStorageStateAsync(string storageStateJson, DateTime? expiresAt, int cookieCount);

    /// <summary>Decrypted storage state, or null if there is none or it cannot be decrypted.</summary>
    Task<string?> GetStorageStateAsync();

    Task SaveCredentialsAsync(LinkedInCredentials credentials);
    Task<LinkedInCredentials?> GetCredentialsAsync();
    Task<bool> DeleteCredentialsAsync();

    /// <summary>Disconnects: removes storage state and credentials.</summary>
    Task<bool> DeleteAsync();
}
