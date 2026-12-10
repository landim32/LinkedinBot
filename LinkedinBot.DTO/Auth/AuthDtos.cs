namespace LinkedinBot.DTO.Auth;

// JSON uses the ASP.NET Core camelCase policy (constitution: no [JsonPropertyName] unless needed).

public class RegisterInfo
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class LoginInfo
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

/// <summary>Response of register and login. <see cref="ExpiresAt"/> is UTC and equals the token "exp".</summary>
public class AuthResult
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public UserInfo User { get; set; } = new();
}

/// <summary>The logged-in user. Never exposes the password hash.</summary>
public class UserInfo
{
    public long UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}
