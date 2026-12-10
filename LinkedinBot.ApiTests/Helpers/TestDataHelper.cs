using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.SearchPreferences;

namespace LinkedinBot.ApiTests.Helpers;

/// <summary>Request payload factories, added as the tests of each controller need them.</summary>
public static class TestDataHelper
{
    public const string PASSWORD = "api-tests-password";

    /// <summary>New account with a unique e-mail, so tests can run many times against the same database.</summary>
    public static RegisterInfo NewRegisterInfo() => new()
    {
        Name = "API Test User",
        Email = $"apitest-{Guid.NewGuid():N}@example.com",
        Password = PASSWORD
    };

    /// <summary>Search preference with only the required fields (the API fills the defaults).</summary>
    public static SearchPreferenceInsertInfo NewSearchPreference(string? name = null) => new()
    {
        Name = name ?? $"API test {Guid.NewGuid():N}"[..20],
        Keywords = ".NET developer"
    };
}
