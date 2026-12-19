using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace AppVolumeController.Services;

/// <summary>Ask Windows for one explicit hotkey. No keyboard hook or background process.</summary>
internal sealed class MiniHotkey : IDisposable
{
    internal static readonly IReadOnlyDictionary<string, (ModifierKeys Mods, Key Key)> Choices =
        new Dictionary<string, (ModifierKeys, Key)>
        {
            ["Off"] = (ModifierKeys.None, Key.None),
            ["Ctrl+Alt+M"] = (ModifierKeys.Control | ModifierKeys.Alt, Key.M),
            ["Ctrl+Shift+F8"] = (ModifierKeys.Control | ModifierKeys.Shift, Key.F8),
            ["Ctrl+Shift+F9"] = (ModifierKeys.Control | ModifierKeys.Shift, Key.F9),
            ["Ctrl+Shift+F10"] = (ModifierKeys.Control | ModifierKeys.Shift, Key.F10)
        };

    private const int WmHotkey = 0x312;
    private const uint NoRepeat = 0x4000;
    private const int FirstId = 0x4321;
    private readonly HwndSource source;
    private readonly nint handle;
    private readonly Action activate;
    private int activeId;
    public string Active { get; private set; } = "Off";

    internal MiniHotkey(Window window, Action activate)
    {
        this.activate = activate;
        handle = new WindowInteropHelper(window).Handle;
        source = HwndSource.FromHwnd(handle);
        source.AddHook(HandleMessage);
    }

    internal bool TrySet(string name)
    {
        if (name == Active) return true;
        if (!Choices.TryGetValue(name, out var chord)) return false;
        // Acquire the replacement first, so a conflict never loses the working binding.
        int nextId = chord.Key == Key.None ? 0 : activeId == FirstId ? FirstId + 1 : FirstId;
        if (nextId != 0 && !RegisterHotKey(handle, nextId, (uint)chord.Mods | NoRepeat, (uint)KeyInterop.VirtualKeyFromKey(chord.Key)))
            return false;
        if (activeId != 0) UnregisterHotKey(handle, activeId);
        activeId = nextId;
        Active = name;
        return true;
    }

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WmHotkey && activeId != 0 && wParam == activeId)
        {
            handled = true;
            source.Dispatcher.BeginInvoke(activate);
        }
        return 0;
    }

    public void Dispose()
    {
        if (activeId != 0) UnregisterHotKey(handle, activeId);
        activeId = 0;
        if (!source.IsDisposed) source.RemoveHook(HandleMessage);
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint window, int id);
}
