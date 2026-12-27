using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace SC2Switcher.Shell;

internal sealed class AppEntry
{
    public string Name = "";
    public string Id = "";        // AppsFolder id: a Store app id (AUMID) or a desktop app's path/id
    public Image? Icon;
}

internal sealed class OpenWindow
{
    public IntPtr Handle;
    public int Pid;
    public string Title = "";
    public string AppName = "";
    public string Exe = "";          // process name, without .exe
    public Image? Icon;
}

/// <summary>Everything the Start menu's "All apps" list shows, and the windows the taskbar would show.</summary>
internal static class AppCatalog
{
    static readonly string[] Papers = { ".chm", ".hlp", ".htm", ".html", ".txt", ".pdf", ".rtf", ".md", ".doc", ".docx" };
    static readonly System.Text.RegularExpressions.Regex Extras = new(@"^uninstall\b|\buninstall(er)?$|\b(read ?me|documentation|release notes|user'?s? (guide|manual)|website|web site|help|manual|license( agreement)?)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The Start menu's extras that aren't apps: uninstallers, manuals and links to websites. Told by what they open and how their
    /// name begins or ends, so an app like "Manual Samuel" or "Get Help" isn't taken for one.</summary>
    internal static bool IsExtra(string name, string id)
    {
        if (id.Contains('!')) return false; // a Store app
        if (id.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || id.StartsWith("https:", StringComparison.OrdinalIgnoreCase)) return true;
        return Papers.Any(x => id.EndsWith(x, StringComparison.OrdinalIgnoreCase)) || Extras.IsMatch(name.Trim());
    }

    /// <summary>All Start-menu apps (desktop and Store). Must run on an STA thread.</summary>
    public static List<AppEntry> LoadApps()
    {
        var list = new List<AppEntry>();
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application")!;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string name = item.Name, id = item.Path;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id)) continue;
                if (IsExtra(name, id)) continue;
                list.Add(new AppEntry { Name = name, Id = id });
            }
            Marshal.FinalReleaseComObject(folder);
            Marshal.FinalReleaseComObject(shell);
        }
        catch (Exception e) { Debug.WriteLine(e); }
        return list.GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                   .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Icon for an AppsFolder id, with transparency. Null if Windows has none.</summary>
    public static Image? AppIcon(string appId, int size) => ShellIcon("shell:AppsFolder\\" + appId, size);

    public static Image? ShellIcon(string parsingName, int size) => ShellImage(parsingName, size, false);

    /// <summary>Picture of a file as Explorer shows it: a thumbnail for photos and videos when <paramref name="thumbnail"/>, otherwise its icon.</summary>
    public static Image? ShellImage(string parsingName, int size, bool thumbnail)
    {
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var obj) != 0 || obj is not IShellItemImageFactory f) return null;
            try
            {
                if (f.GetImage(new SIZE { cx = size, cy = size }, (thumbnail ? SIIGBF_BIGGERSIZEOK : SIIGBF_BIGGERSIZEOK | SIIGBF_ICONONLY), out hbmp) != 0) return null;
            }
            finally { Marshal.ReleaseComObject(f); }
            return FromHBitmap(hbmp);
        }
        catch { return null; }
        finally { if (hbmp != IntPtr.Zero) DeleteObject(hbmp); }
    }

    /// <summary>HBITMAP to a Bitmap that keeps its alpha channel (Image.FromHbitmap drops it).</summary>
    static Image? FromHBitmap(IntPtr hbmp)
    {
        using var src = Image.FromHbitmap(hbmp);
        if (Image.GetPixelFormatSize(src.PixelFormat) != 32) return new Bitmap(src);
        var rect = new Rectangle(0, 0, src.Width, src.Height);
        var data = src.LockBits(rect, ImageLockMode.ReadOnly, src.PixelFormat);
        try
        {
            var dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
            var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new byte[src.Width * 4];
                bool anyAlpha = false;
                for (int y = 0; y < src.Height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    for (int x = 3; x < row.Length && !anyAlpha; x += 4) if (row[x] != 0) anyAlpha = true;
                    Marshal.Copy(row, 0, dd.Scan0 + y * dd.Stride, row.Length);
                }
                if (!anyAlpha)
                {
                    // Icon without an alpha channel: make it opaque.
                    for (int y = 0; y < src.Height; y++)
                    {
                        Marshal.Copy(dd.Scan0 + y * dd.Stride, row, 0, row.Length);
                        for (int x = 3; x < row.Length; x += 4) row[x] = 255;
                        Marshal.Copy(row, 0, dd.Scan0 + y * dd.Stride, row.Length);
                    }
                }
            }
            finally { dst.UnlockBits(dd); }
            return dst;
        }
        finally { src.UnlockBits(data); }
    }

    /// <summary>The windows a taskbar would show, most recently used first.</summary>
    // Processes that host other apps' windows: the window title is the real app name (Android apps, Store apps, Java).
    static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase) { "WsaClient", "ApplicationFrameHost", "javaw", "java", "WWAHost", "msrdc" };

    /// <summary>
    /// The name the Start menu uses for a window: by its app id (AUMID), then by its exe, then the host's window title,
    /// then the exe's description.
    /// </summary>
    static string NameFor(OpenWindow w, string process, string? path, List<AppEntry>? apps)
    {
        if (apps != null)
        {
            var aumid = WindowAppId(w.Handle);
            if (!string.IsNullOrEmpty(aumid))
            {
                var hit = apps.FirstOrDefault(a => string.Equals(a.Id, aumid, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit.Name;
            }
        }
        if (Hosts.Contains(process)) return w.Title;
        if (apps != null && path != null)
        {
            var file = Path.GetFileName(path);
            var hit = apps.FirstOrDefault(a => string.Equals(a.Id, path, StringComparison.OrdinalIgnoreCase))
                   ?? apps.FirstOrDefault(a => a.Id.EndsWith("\\" + file, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit.Name;
        }
        if (path != null)
            try { var d = FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? d[..^4] : d; /* Notepad calls itself "Notepad.exe" */ } catch { }
        return process;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        int GetCount(out uint n);
        int GetAt(uint i, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
    }
    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p; public IntPtr p2; }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT pv);

    /// <summary>The window's AppUserModelID, which is how the taskbar groups it with its Start menu entry.</summary>
    static string? WindowAppId(IntPtr h)
    {
        try
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(h, ref iid, out var store) != 0 || store == null) return null;
            try
            {
                var key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
                if (store.GetValue(ref key, out var pv) != 0) return null;
                string? s = pv.vt == 31 /*VT_LPWSTR*/ ? Marshal.PtrToStringUni(pv.p) : null;
                PropVariantClear(ref pv);
                return s;
            }
            finally { Marshal.ReleaseComObject(store); }
        }
        catch { return null; }
    }

    public static List<OpenWindow> OpenWindows()
    {
        var apps = IconCache.Apps();
        var result = new List<OpenWindow>();
        int self = Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero) return true;
            long ex = GetWindowLongPtr(h, -20).ToInt64();
            if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;                 // tool windows (unless APPWINDOW)
            if ((ex & 0x08000000) != 0 && (ex & 0x40000) == 0) return true;           // NOACTIVATE overlays
            if (DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return true;
            int len = GetWindowTextLength(h);
            if (len == 0) return true;
            var cls = new StringBuilder(64); GetClassName(h, cls, 64);
            if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == self) return true;
            var sb = new StringBuilder(len + 1);
            GetWindowText(h, sb, sb.Capacity);
            result.Add(new OpenWindow { Handle = h, Pid = (int)pid, Title = sb.ToString() });
            return true;
        }, IntPtr.Zero);
        foreach (var w in result)
        {
            try
            {
                using var p = Process.GetProcessById(w.Pid);
                string? path = null;
                try { path = p.MainModule?.FileName; } catch { }
                w.Exe = p.ProcessName;
                w.AppName = NameFor(w, p.ProcessName, path, apps);
                w.Icon = WindowIcon(w.Handle) ?? (path != null ? ShellIcon(path, 64) : null);
            }
            catch { }
        }
        return result;
    }

    static Image? WindowIcon(IntPtr h)
    {
        try
        {
            IntPtr hi = SendMessageTimeout(h, 0x7F /*WM_GETICON*/, (IntPtr)1 /*ICON_BIG*/, IntPtr.Zero);
            if (hi == IntPtr.Zero) hi = SendMessageTimeout(h, 0x7F, (IntPtr)2 /*ICON_SMALL2*/, IntPtr.Zero);
            if (hi == IntPtr.Zero) hi = GetClassLongPtr(h, -14 /*GCLP_HICON*/);
            if (hi == IntPtr.Zero) return null;
            using var ic = Icon.FromHandle(hi);
            return ic.ToBitmap();
        }
        catch { return null; }
    }

    static IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        SendMessageTimeoutW(h, msg, w, l, 2 /*SMTO_ABORTIFHUNG*/, 200, out var r);
        return r;
    }

    // ------------------------------------------------------------------ interop
    const uint SIIGBF_BIGGERSIZEOK = 0x1, SIIGBF_ICONONLY = 0x4;
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, uint flags, out IntPtr phbm); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
    [DllImport("user32.dll")] static extern IntPtr GetClassLongPtr(IntPtr h, int idx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
}

