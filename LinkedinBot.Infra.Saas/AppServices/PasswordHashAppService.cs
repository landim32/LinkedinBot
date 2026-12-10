using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.AspNetCore.Identity;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>PBKDF2-HMAC-SHA256 with salt (ASP.NET Core Identity v3 format), skill dotnet-auth.</summary>
public class PasswordHashAppService : IPasswordHashAppService
{
    private static readonly object HASH_OWNER = new();
    private readonly PasswordHasher<object> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(HASH_OWNER, password);

    public (bool Valid, bool NeedsRehash) Verify(string passwordHash, string password)
    {
        var result = _hasher.VerifyHashedPassword(HASH_OWNER, passwordHash, password);
        return (result != PasswordVerificationResult.Failed,
                result == PasswordVerificationResult.SuccessRehashNeeded);
    }
}
