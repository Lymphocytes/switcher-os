using System.Diagnostics;
using System.Runtime.InteropServices;

// SwitcherSignal.exe game-mode | menu | fix | report | shell
// What the "Game mode" and "Controller menu" shortcuts run. It asks the running switcher (which runs as administrator)
// to switch to game mode or open its controller menu. Runs as you, without admin rights, so there's no prompt.
// If the switcher isn't running, it starts it the way sign-in does (its scheduled task) and then asks.
static class P
{
    const string GameMode = @"Local\SC2Switcher.Signal.GameMode", Menu = @"Local\SC2Switcher.Signal.Menu",
        Fix = @"Local\SC2Switcher.Signal.Fix", Report = @"Local\SC2Switcher.Signal.Report";

    [STAThread]
    static int Main(string[] args)
    {
        if (args.FirstOrDefault()?.ToLowerInvariant() == "shell") return Starter.Run(keep: args.Contains("--keep"));
        string? name = args.FirstOrDefault()?.ToLowerInvariant() switch { "game-mode" => GameMode, "menu" => Menu, "fix" => Fix, "report" => Report, _ => null };
        if (name == null) { MessageBoxW(IntPtr.Zero, "Use: SwitcherSignal.exe game-mode | menu | fix | report", "Switcher", 0x40); return 2; }
        if (Signal(name)) return 0;
        // Not running: start it, then wait up to 20 s for it to be ready.
        try { using var p = Process.Start(new ProcessStartInfo("schtasks.exe", "/run /tn \"SC2 Switcher at logon\"") { CreateNoWindow = true, UseShellExecute = false }); p?.WaitForExit(10000); } catch { }
        for (int i = 0; i < 80; i++) { Thread.Sleep(250); if (Signal(name)) return 0; }
        MessageBoxW(IntPtr.Zero, "The switcher isn't running and couldn't be started.\nSign out and in again, or restart the PC. If that doesn't help, run SwitcherOS-Setup.exe again.", "Switcher", 0x40);
        return 1;
    }

    static bool Signal(string name)
    {
        IntPtr h = OpenEvent(0x0002 /* EVENT_MODIFY_STATE */, false, name);
        if (h == IntPtr.Zero) return false;
        try { return SetEvent(h); } finally { CloseHandle(h); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenEvent(uint access, bool inherit, string name);
    [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}
