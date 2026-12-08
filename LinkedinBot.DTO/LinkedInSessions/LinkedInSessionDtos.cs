namespace LinkedinBot.DTO.LinkedInSessions;

/// <summary>Optional LinkedIn login. ToString never prints the password (e.g. if a request gets logged).</summary>
public record LinkedInCredentialsInfo(string Email, string Password)
{
    public override string ToString() => $"LinkedInCredentialsInfo {{ Email = {Email}, Password = *** }}";
}
