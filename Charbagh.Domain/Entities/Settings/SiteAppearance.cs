namespace Charbagh.Domain.Entities.Settings;

public sealed class SiteAppearance
{
    public int Id { get; private set; }
    public string ActivePaletteId { get; private set; } = "charbagh-classic";
    public DateTime UpdatedAtUtc { get; private set; }

    private SiteAppearance() { }

    public static SiteAppearance CreateDefault() => new()
    {
        Id = 1,
        ActivePaletteId = "charbagh-classic",
        UpdatedAtUtc = DateTime.UtcNow
    };

    public void SetPalette(string paletteId)
    {
        if (string.IsNullOrWhiteSpace(paletteId) || paletteId.Length > 64)
            throw new ArgumentException("Palette identifier is invalid.", nameof(paletteId));

        ActivePaletteId = paletteId.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
