namespace IRLMMO.Admin.Options;

public sealed class AdminApiOptions
{
    public const string SectionName = "AdminApi";

    public string BaseUrl { get; set; } = "http://localhost:5080";

    // Short interactive reads/login operations retain the existing bounded timeout.
    public int TimeoutSeconds { get; set; } = 30;

    // Phase 13.45 R1: authored-room regeneration is intentionally CPU-heavy and may need
    // substantially longer than an ordinary catalogue/preview request. This is mutation-only.
    public int DungeonRegenerationTimeoutSeconds { get; set; } = 600;
}
