namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: the user's current resume (table saas.resumes, one per user; a new upload replaces it). The PDF lives in
/// file storage under <see cref="StorageKey"/>. The resume content (file name, extracted text, Markdown and the PDF
/// itself) is a secret (constitution): it is stored only encrypted, bound to the user (IUserDataProtector).
/// </summary>
public class UserResume
{
    /// <summary>Max characters of the plain file name.</summary>
    public const int FILE_NAME_MAX_CHARACTERS = 255;

    /// <summary>Max characters of the plain text extracted from the PDF (larger PDFs are rejected with 422).</summary>
    public const int EXTRACTED_TEXT_MAX_CHARACTERS = 100_000;

    /// <summary>Max characters of the plain Markdown (edits above it get 400; AI output is cut to it).</summary>
    public const int MARKDOWN_MAX_CHARACTERS = 50_000;

    public const int STORAGE_KEY_MAX_LENGTH = 260;

    // Column sizes of the encrypted values (varchar with MaxLength, constitution).
    public static readonly int ENCRYPTED_FILE_NAME_MAX_LENGTH = EncryptedMaxLength(FILE_NAME_MAX_CHARACTERS);
    public static readonly int ENCRYPTED_EXTRACTED_TEXT_MAX_LENGTH = EncryptedMaxLength(EXTRACTED_TEXT_MAX_CHARACTERS);
    public static readonly int ENCRYPTED_MARKDOWN_MAX_LENGTH = EncryptedMaxLength(MARKDOWN_MAX_CHARACTERS);

    public long ResumeId { get; set; }
    public long UserId { get; set; }

    /// <summary>Encrypted original file name (sanitized), only for display/download.</summary>
    public string EncryptedFileName { get; set; } = string.Empty;

    /// <summary>Server-generated storage key, users/{userId}/resume/{guid}.pdf (never from user input).</summary>
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>Size of the plain PDF.</summary>
    public long SizeBytes { get; set; }

    /// <summary>Encrypted plain text extracted from the PDF (input of the AI conversion).</summary>
    public string EncryptedExtractedText { get; set; } = string.Empty;

    /// <summary>Encrypted Markdown (AI-generated, then optionally edited by the user).</summary>
    public string EncryptedMarkdown { get; set; } = string.Empty;

    /// <summary>False when the AI conversion failed and the Markdown is the extracted text.</summary>
    public bool MarkdownGeneratedByAi { get; set; } = true;

    public bool MarkdownEditedByUser { get; set; }

    public DateTime UploadedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// Length of the encrypted text of up to <paramref name="maxCharacters"/> characters: UTF-8 (≤ 3 bytes per
    /// char) + Data Protection overhead (header, key id, IV, MAC, padding ≤ 128 bytes), in base64url.
    /// </summary>
    public static int EncryptedMaxLength(int maxCharacters) => ((maxCharacters * 3 + 128) + 2) / 3 * 4;
}
