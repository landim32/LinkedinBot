namespace LinkedinBot.Infra.Saas.Data;

/// <summary>
/// A Data Protection key (table saas.data_protection_keys). Infrastructure only: not a business entity and not
/// owned by a user. Outside Development the XML holds the key encrypted with the DataProtection certificate.
/// </summary>
public class DataProtectionKey
{
    public const int FRIENDLY_NAME_MAX_LENGTH = 100;
    public const int XML_MAX_LENGTH = 20_000;

    public long DataProtectionKeyId { get; set; }
    public string FriendlyName { get; set; } = string.Empty;
    public string Xml { get; set; } = string.Empty;
}
