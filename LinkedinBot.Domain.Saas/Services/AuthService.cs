using System.Net.Mail;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

public class AuthService : IAuthService
{
    public const string INVALID_CREDENTIALS = "Invalid e-mail or password.";
    public const string EMAIL_IN_USE = "This e-mail is already in use.";
    public const int MIN_PASSWORD_LENGTH = 8;

    private static readonly string[] ROLES = [UserRoles.USER];

    // Hash checked when the e-mail does not exist, so a missing account costs the same time as a wrong
    // password (no user enumeration by response time). Computed once per process.
    private static string? _dummyHash;

    private readonly IUserRepository _users;
    private readonly IPasswordHashAppService _passwordHash;
    private readonly IJwtTokenAppService _jwtToken;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository users,
        IPasswordHashAppService passwordHash,
        IJwtTokenAppService jwtToken,
        ILogger<AuthService> logger)
    {
        _users = users;
        _passwordHash = passwordHash;
        _jwtToken = jwtToken;
        _logger = logger;
    }

    public async Task<AuthResult> RegisterAsync(RegisterInfo info)
    {
        var name = info.Name?.Trim() ?? string.Empty;
        var email = NormalizeEmail(info.Email);
        var password = info.Password ?? string.Empty;
        Validate(name, email, password);

        if (await _users.ExistsEmailAsync(email))
            throw new ConflictException(EMAIL_IN_USE);

        var user = new User
        {
            Name = name,
            Email = email,
            PasswordHash = _passwordHash.Hash(password),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        await _users.InsertAsync(user);

        _logger.LogInformation("User {UserId} registered.", user.UserId);
        return BuildResult(user);
    }

    public async Task<AuthResult> LoginAsync(LoginInfo info)
    {
        var email = NormalizeEmail(info.Email);
        var password = info.Password ?? string.Empty;

        var user = string.IsNullOrEmpty(email) ? null : await _users.GetByEmailAsync(email);
        if (user is null || !user.IsActive || string.IsNullOrEmpty(user.PasswordHash))
        {
            _passwordHash.Verify(DummyHash(), password);
            throw new UnauthorizedException(INVALID_CREDENTIALS);
        }

        var (valid, needsRehash) = _passwordHash.Verify(user.PasswordHash, password);
        if (!valid)
        {
            _logger.LogWarning("Failed login for user {UserId}.", user.UserId);
            throw new UnauthorizedException(INVALID_CREDENTIALS);
        }

        if (needsRehash)
        {
            user.PasswordHash = _passwordHash.Hash(password);
            await _users.UpdateAsync(user);
        }

        _logger.LogInformation("User {UserId} logged in.", user.UserId);
        return BuildResult(user);
    }

    public async Task<UserInfo> GetMeAsync(long userId)
    {
        var user = await _users.GetByIdAsync(userId);
        if (user is null || !user.IsActive)
            throw new UnauthorizedException();
        return ToInfo(user);
    }

    internal static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static void Validate(string name, string email, string password)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrEmpty(name))
            errors["name"] = ["Name is required."];
        else if (name.Length > User.NAME_MAX_LENGTH)
            errors["name"] = [$"Name must have at most {User.NAME_MAX_LENGTH} characters."];

        if (!IsValidEmail(email))
            errors["email"] = ["A valid e-mail is required."];

        if (password.Length < MIN_PASSWORD_LENGTH)
            errors["password"] = [$"Password must have at least {MIN_PASSWORD_LENGTH} characters."];

        if (errors.Count > 0)
            throw new ValidationException(errors);
    }

    private static bool IsValidEmail(string email)
    {
        if (string.IsNullOrEmpty(email) || email.Length > User.EMAIL_MAX_LENGTH)
            return false;
        return MailAddress.TryCreate(email, out var address) && address.Address == email;
    }

    private string DummyHash() => _dummyHash ??= _passwordHash.Hash(Guid.NewGuid().ToString("N"));

    private AuthResult BuildResult(User user)
    {
        var (token, expiresAt) = _jwtToken.Generate(user.UserId, user.Email, user.Name, ROLES);
        return new AuthResult { Token = token, ExpiresAt = expiresAt, User = ToInfo(user) };
    }

    private static UserInfo ToInfo(User user) =>
        new() { UserId = user.UserId, Name = user.Name, Email = user.Email };
}
