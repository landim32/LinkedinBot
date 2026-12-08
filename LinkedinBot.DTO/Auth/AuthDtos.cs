namespace LinkedinBot.DTO.Auth;

public record RegisterInfo(string Email, string Password, string Name);

public record ConfirmEmailInfo(Guid UserId, string Token);

public record EmailInfo(string Email);

/// <param name="Client">"web" (default) or "extension".</param>
public record LoginInfo(string Email, string Password, string? Client);

public record RefreshTokenInfo(string RefreshToken);

public record ResetPasswordInfo(string Email, string Token, string NewPassword);

/// <summary>Token pair returned by login, refresh and extension-token.</summary>
public record AuthResult(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    string Scope,
    string TokenType = "Bearer");

/// <summary>The logged-in user (never exposes the password hash).</summary>
public record UserInfo(Guid Id, string Email, string Name, string Scope);

public record MessageResult(string Message);
