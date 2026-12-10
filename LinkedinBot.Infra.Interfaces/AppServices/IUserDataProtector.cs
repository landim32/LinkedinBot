namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS: encryption at rest of a user's sensitive data (resume, LinkedIn session, ...). The key purpose is bound to the user id and to
/// the field, so a value of one user (or of another field) cannot be decrypted as another one.
/// </summary>
public interface IUserDataProtector
{
    string Protect(long userId, string purpose, string plaintext);
    string Unprotect(long userId, string purpose, string protectedText);

    /// <summary>
    /// Decrypts and tells whether the value was encrypted with a key that is no longer the default one (keys rotate):
    /// the caller should then encrypt it again with <see cref="Protect(long, string, string)"/>.
    /// </summary>
    string Unprotect(long userId, string purpose, string protectedText, out bool requiresMigration);
    byte[] Protect(long userId, string purpose, byte[] plaintext);
    byte[] Unprotect(long userId, string purpose, byte[] protectedData);
}
