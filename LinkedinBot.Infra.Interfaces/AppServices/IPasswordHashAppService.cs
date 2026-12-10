namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: password hashing (PBKDF2 with salt, ASP.NET Core Identity format).</summary>
public interface IPasswordHashAppService
{
    string Hash(string password);

    /// <summary>Returns (valid, needs rehash).</summary>
    (bool Valid, bool NeedsRehash) Verify(string passwordHash, string password);
}
