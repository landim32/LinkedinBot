using System.Text.Json;
using System.Text.Json.Nodes;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.Domain.Saas.Services;

public class LinkedInSessionService : ILinkedInSessionService
{
    public const int MAX_STORAGE_STATE_BYTES = 256 * 1024;
    private const string AuthCookie = "li_at";

    private readonly ILinkedInSessionVault _vault;

    public LinkedInSessionService(ILinkedInSessionVault vault)
    {
        _vault = vault;
    }

    public async Task<LinkedInSessionStatus> GetStatusAsync() =>
        await _vault.GetStatusAsync() ?? throw new NotFoundException();

    public async Task<LinkedInSessionStatus> SaveStorageStateAsync(
        Stream content, long? contentLength, CancellationToken cancellationToken = default)
    {
        if (contentLength > MAX_STORAGE_STATE_BYTES)
            throw new PayloadTooLargeException("Storage state too large.");

        JsonObject? root;
        try
        {
            using var limited = new MemoryStream();
            await content.CopyToAsync(limited, cancellationToken);
            if (limited.Length > MAX_STORAGE_STATE_BYTES)
                throw new PayloadTooLargeException("Storage state too large.");
            root = JsonNode.Parse(limited.ToArray()) as JsonObject;
        }
        catch (JsonException)
        {
            root = null;
        }

        if (root?["cookies"] is not JsonArray cookies)
            throw new BadRequestException("Expected a Playwright storage state: { \"cookies\": [...], \"origins\": [...] }.");

        var kept = new JsonArray();
        DateTime? expiresAt = null;
        var hasAuthCookie = false;

        foreach (var cookie in cookies.OfType<JsonObject>())
        {
            var domain = cookie["domain"]?.GetValue<string>()?.TrimStart('.').ToLowerInvariant();
            var name = cookie["name"]?.GetValue<string>();
            var value = cookie["value"]?.GetValue<string>();
            if (domain is null || name is null || value is null || !IsLinkedInDomain(domain))
                continue;

            if (name == AuthCookie && value.Length > 0)
            {
                hasAuthCookie = true;
                if (cookie["expires"] is JsonValue expires && expires.TryGetValue<double>(out var seconds) && seconds > 0)
                    expiresAt = DateTimeOffset.FromUnixTimeSeconds((long)seconds).UtcDateTime;
            }

            kept.Add(cookie.DeepClone());
        }

        if (!hasAuthCookie)
            throw new BadRequestException("The LinkedIn login cookie (li_at) was not found: log in to LinkedIn first.");
        if (expiresAt is { } exp && exp <= DateTime.UtcNow)
            throw new BadRequestException("The LinkedIn session has already expired: log in to LinkedIn again.");

        var origins = new JsonArray();
        if (root["origins"] is JsonArray allOrigins)
        {
            foreach (var origin in allOrigins.OfType<JsonObject>())
            {
                if (Uri.TryCreate(origin["origin"]?.GetValue<string>(), UriKind.Absolute, out var uri) && IsLinkedInDomain(uri.Host))
                    origins.Add(origin.DeepClone());
            }
        }

        var filtered = new JsonObject { ["cookies"] = kept, ["origins"] = origins };
        await _vault.SaveStorageStateAsync(filtered.ToJsonString(), expiresAt, kept.Count);
        return await GetStatusAsync();
    }

    public async Task<LinkedInSessionStatus> SaveCredentialsAsync(LinkedInCredentialsInfo info)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(info.Email) || info.Email.Length > 254 || !info.Email.Contains('@'))
            errors[nameof(info.Email)] = ["A valid e-mail is required."];
        if (string.IsNullOrEmpty(info.Password) || info.Password.Length > 200)
            errors[nameof(info.Password)] = ["Required, up to 200 characters."];
        if (errors.Count > 0)
            throw new ValidationException(errors);

        await _vault.SaveCredentialsAsync(new LinkedInCredentials(info.Email.Trim(), info.Password));
        return await GetStatusAsync();
    }

    public async Task DeleteCredentialsAsync()
    {
        if (!await _vault.DeleteCredentialsAsync())
            throw new NotFoundException();
    }

    public async Task DeleteAsync()
    {
        if (!await _vault.DeleteAsync())
            throw new NotFoundException();
    }

    internal static bool IsLinkedInDomain(string host) =>
        host.Equals("linkedin.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase);
}
