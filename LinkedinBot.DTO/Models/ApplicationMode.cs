namespace LinkedinBot.DTO.Models;

/// <summary>
/// Selects which job postings the bot pursues and how.
/// </summary>
public enum ApplicationMode
{
    /// <summary>
    /// Only "Cadastro Simplificado" (Easy Apply) postings. Search is restricted with f_AL=true.
    /// This is the default and reproduces the behavior the bot had before external mode existed.
    /// </summary>
    EasyApplyOnly,

    /// <summary>
    /// Only postings that are not Easy Apply. The Easy Apply search restriction is removed and
    /// each compatible posting gets an assisted-fill tab on the employer's own site.
    /// Requires a visible browser.
    /// </summary>
    ExternalOnly,

    /// <summary>
    /// Both kinds in the same run: Easy Apply postings are applied to automatically, external
    /// postings get an assisted-fill tab. Requires a visible browser.
    /// </summary>
    Both
}
