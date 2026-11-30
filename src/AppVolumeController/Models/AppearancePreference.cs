namespace AppVolumeController.Models;

public sealed class AppearancePreference
{
    public static readonly string[] ValidThemes =
    {
        "System", "Light", "Warm Cream", "Dark", "Steam Deck", "Cyber Neon", "Emerald Night", "High contrast"
    };

    public static readonly string[] PresetAccents =
    {
        "Teal", "Blue", "Ice", "Violet", "Magenta", "Crimson", "Orange", "Amber", "Lime", "Emerald"
    };

    public string Theme { get; set; } = "System";
    public string Accent { get; set; } = "Teal";
    public string CustomAccent { get; set; } = "#14B8A6";
    public double TextScale { get; set; } = 1;

    public AppearancePreference Copy() => new()
    {
        Theme = Theme,
        Accent = Accent,
        CustomAccent = CustomAccent,
        TextScale = TextScale
    };

    public void Normalize()
    {
        if (!ValidThemes.Contains(Theme, StringComparer.Ordinal)) Theme = "System";
        if (Accent != "Custom" && !PresetAccents.Contains(Accent, StringComparer.Ordinal)) Accent = "Teal";
        if (!Services.ThemeService.TryParseHex(CustomAccent, out _)) CustomAccent = "#14B8A6";
        if (TextScale is not (1 or 1.25 or 1.5 or 2)) TextScale = 1;
    }
}
