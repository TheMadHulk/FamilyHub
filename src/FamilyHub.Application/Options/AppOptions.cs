namespace FamilyHub.Application.Options;

public class AuthOptions
{
    public const string SectionName = "Auth";
    public List<string> AllowedEmails { get; set; } = [];
}

public class OpenAiOptions
{
    public const string SectionName = "OpenAI";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4.1-nano";
}

public class GoogleOptions
{
    public const string SectionName = "Google";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string CalendarId { get; set; } = "primary";
}

public class VaultOptions
{
    public const string SectionName = "Vault";
    public string EncryptionKey { get; set; } = string.Empty;
    public int PinSessionMinutes { get; set; } = 15;
}

public class RotaOptions
{
    public const string SectionName = "Rota";
    public string DateColumn { get; set; } = "Date";
    public string ShiftColumn { get; set; } = "Shift";
    public string? NameColumn { get; set; }
    public string DefaultFamilyMemberName { get; set; } = "Binta";
    /// <summary>Staff name to find in column A of APEX rota spreadsheets.</summary>
    public string StaffNameMatch { get; set; } = "Binta";
}
