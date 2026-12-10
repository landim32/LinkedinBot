using System.Text;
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

    /// <summary>
    /// A valid one-page PDF with <paramref name="text"/> (Helvetica), with a correct xref table, so the API can extract
    /// the text. Only ASCII without parentheses or backslashes.
    /// </summary>
    public static byte[] NewResumePdf(string text = "Maria Silva - Senior .NET Developer")
    {
        var content = $"BT /F1 12 Tf 50 700 Td ({text}) Tj ET";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        ];

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    public const string LI_AT_VALUE = "AQEDAR-api-test-token";

    /// <summary>A Playwright storage state with a LinkedIn login cookie (valid for 30 days) and a third-party cookie.</summary>
    public static string NewStorageState()
    {
        var expires = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
        return $$"""
            {
              "cookies": [
                { "name": "li_at", "value": "{{LI_AT_VALUE}}", "domain": ".www.linkedin.com", "path": "/", "expires": {{expires}}, "httpOnly": true, "secure": true, "sameSite": "None" },
                { "name": "_ga", "value": "tracker", "domain": ".google.com", "path": "/", "expires": -1, "httpOnly": false, "secure": true, "sameSite": "Lax" }
              ],
              "origins": []
            }
            """;
    }
}
