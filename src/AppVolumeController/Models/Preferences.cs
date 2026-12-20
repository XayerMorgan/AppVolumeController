using System.IO;
using System.Text.Json;

namespace AppVolumeController.Models;

public sealed class AppPreference
{
    public bool Favorite { get; set; }
    public int? Volume { get; set; }
    public bool? Muted { get; set; }
}

public sealed class Preferences
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public List<SavedMix> Mixes { get; set; } = [];
    public string MiniShortcut { get; set; } = "Off";
    public bool RememberVolumes { get; set; }
    public AppearancePreference Appearance { get; set; } = new();
    public Dictionary<string, AppPreference> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AppVolumeController", "preferences.json");

    public static Preferences Load(string? path = null)
    {
        try
        {
            var prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path ?? FilePath)) ?? new();
            var apps = new Dictionary<string, AppPreference>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in prefs.Apps ?? [])
            {
                if (value == null || string.IsNullOrWhiteSpace(key)) continue;
                if (value.Volume is < 0 or > 100) value.Volume = null;
                apps[key] = value;
            }
            prefs.Apps = apps;
            prefs.Appearance ??= new();
            prefs.Appearance.Normalize();
            prefs.Mixes = SavedMix.Normalize(prefs.Mixes);
            if (string.IsNullOrWhiteSpace(prefs.MiniShortcut) || !Services.MiniHotkey.Choices.ContainsKey(prefs.MiniShortcut))
                prefs.MiniShortcut = "Off";
            return prefs;
        }
        catch (JsonException)
        {
            TryBackupCorrupt(path ?? FilePath);
            return new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    private static void TryBackupCorrupt(string sourcePath)
    {
        try
        {
            if (File.Exists(sourcePath))
                File.Copy(sourcePath, sourcePath + ".corrupt.bak", overwrite: true);
        }
        catch { }
    }

    public void Save(string? path = null)
    {
        path = Path.GetFullPath(path ?? FilePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, Options));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public AppPreference For(string key)
    {
        if (!Apps.TryGetValue(key, out var pref))
            Apps[key] = pref = new() { Favorite = key is "blackdesert64" or "blackdesert" or "discord" };
        return pref;
    }
}
