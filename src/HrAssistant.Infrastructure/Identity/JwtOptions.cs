namespace HrAssistant.Infrastructure.Identity;

/// <summary>Bound from the "Jwt" configuration section (Jwt__Key etc. come from .env / environment).</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "HrAssistant";
    public string Audience { get; set; } = "HrAssistant";
    public int ExpiryMinutes { get; set; } = 480;
}
