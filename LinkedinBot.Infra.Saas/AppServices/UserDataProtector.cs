using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.AspNetCore.DataProtection;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// ASP.NET Core Data Protection (AES-256-CBC + HMACSHA256) with the purpose chain
/// "LinkedinBot.Saas" → "user:{id}" → field: a value only decrypts for the same user and field. Keys rotate
/// (old keys keep decrypting) and live in the SaaS database, encrypted with a certificate outside Development.
/// </summary>
public class UserDataProtector : IUserDataProtector
{
    public const string ROOT_PURPOSE = "LinkedinBot.Saas";

    private readonly IDataProtectionProvider _provider;

    public UserDataProtector(IDataProtectionProvider provider)
    {
        _provider = provider;
    }

    public string Protect(long userId, string purpose, string plaintext) => For(userId, purpose).Protect(plaintext);

    public string Unprotect(long userId, string purpose, string protectedText) => For(userId, purpose).Unprotect(protectedText);

    public byte[] Protect(long userId, string purpose, byte[] plaintext) => For(userId, purpose).Protect(plaintext);

    public byte[] Unprotect(long userId, string purpose, byte[] protectedData) => For(userId, purpose).Unprotect(protectedData);

    private IDataProtector For(long userId, string purpose)
    {
        if (userId <= 0)
            throw new UnauthorizedException();
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        return _provider.CreateProtector(ROOT_PURPOSE, $"user:{userId}", purpose);
    }
}
