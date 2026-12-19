using System.IO;
using System.Runtime.InteropServices;

namespace AppVolumeController.Services;

internal static class DesktopIntegration
{
    // Match the installed shortcuts across upgrades. A standalone file has no
    // installed shortcut, so let the shell associate its pin with the EXE path.
    internal const string AppId = "XayerMorgan.AppVolumeController";
    internal const string DemoId = AppId + ".Demo";
#if STANDALONE
    internal static bool Standalone => true;
#else
    internal static bool Standalone => false;
#endif

    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string id);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int GetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] out string id);

    internal static void Initialize(bool demo)
    {
        if (!Standalone)
            SetCurrentProcessExplicitAppUserModelID(demo ? DemoId : AppId);
    }

    internal static bool HasMixerIdentity() =>
        GetCurrentProcessExplicitAppUserModelID(out var id) == 0 && id == AppId;

    internal static string ReadHelp()
    {
        using var stream = typeof(DesktopIntegration).Assembly.GetManifestResourceStream("AppVolumeController.Help.html")
            ?? throw new FileNotFoundException("The embedded user guide is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static string HelpPath()
    {
        var installed = Path.Combine(AppContext.BaseDirectory, "HELP.html");
        if (!Standalone && File.Exists(installed)) return installed;

        // The standalone can live in a read-only folder. Never rely on a sibling HTML file.
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(local))
        {
            try { return WriteGuide(local); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // Some Windows profiles allow temporary storage but restrict local app data.
            }
        }
        return WriteGuide(Path.GetTempPath());
    }

    private static string WriteGuide(string root)
    {
        var folder = Path.Combine(root, "AppVolumeController", "Help");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "HELP.html");
        var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temp, ReadHelp());
            File.Move(temp, path, overwrite: true);
            return path;
        }
        finally { File.Delete(temp); }
    }
}
