namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS: encryption at rest of a user's sensitive data (resume, ...). The key purpose is bound to the user id and to
/// the field, so a value of one user (or of another field) cannot be decrypted as another one.
/// </summary>
public interface IUserDataProtector
{
    string Protect(long userId, string purpose, string plaintext);
    string Unprotect(long userId, string purpose, string protectedText);
    byte[] Protect(long userId, string purpose, byte[] plaintext);
    byte[] Unprotect(long userId, string purpose, byte[] protectedData);
}
