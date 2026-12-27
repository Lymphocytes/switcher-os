using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.VisualBasic.FileIO;
using SC2Switcher.UI;

namespace SC2Switcher.Shell;

/// <summary>
/// Controller-friendly file manager that stands in for File Explorer in shell mode.
/// Left: places and drives. Right: the folder as a grid of icons/thumbnails.
/// A open · B up/back · Y select · X actions (copy, cut, paste, rename, delete, zip, properties…) · ≡ view · ⧉ search.
/// </summary>
internal sealed class FilesScreen : ScreenForm
{
    sealed class Entry
    {
        public string Name = "", Path = "", Sub = "", Glyph = "", Free = "";
        public bool IsDir, IsDrive, IsPlace;
        public long Size;
        public DateTime Modified;
        public float Used = -1; // drives: fraction used
    }
    sealed class MenuItem { public string Title = "", Glyph = ""; public string? Sub, Value; public bool? On; public Hue Hue = Hue.Blue; public Action Run = () => { }; public bool Danger, Info; }
    public sealed record BinEntry(string Name, string Path, long Size, string From, string When, bool IsDir, DateTime Deleted);
    enum SortBy { Name, Date, Size, Type }

    readonly Action<string, string> _addGame;
    readonly OnScreenKeyboard _kb;
    Action<string>? _kbDone;

    string? _path;                       // null = Home (quick access + drives)
    readonly Stack<string?> _back = new(), _forward = new();
    List<Entry> _entries = new();
    List<Entry> _places = new();
    readonly HashSet<string> _picked = new(StringComparer.OrdinalIgnoreCase);
    int _sel, _side, _cols = 5;
    bool _inSide;
    readonly ListMotion _grid, _sideList, _menuList;
    readonly List<(RectangleF R, int I)> _hits = new(), _sideHits = new(), _menuHits = new();
    SortBy _sort = SortBy.Name;
    bool _desc, _hidden, _thumbs = true;
    string? _search;                      // showing search results for this text
    List<string> _clip = new(); bool _clipCut; uint _clipSeq; // what Files itself copied or cut, good until something else is copied
    List<MenuItem>? _menu; string _menuTitle = ""; int _menuSel;
    MenuItem? _armed; long _armedUntil;
    string? _busy;                        // the message while something goes on
    readonly List<string> _jobs = new();  // copying, zipping and so on: their messages come back after a folder has loaded
    string? _problem;                     // why a folder shows nothing
    FileSystemWatcher? _watch;
    int _loadGen;

    public FilesScreen(Engine engine, Action<string, string> addGame) : base(engine, "Files")
    {
        _addGame = addGame;
        _grid = new ListMotion(M, "files"); _sideList = new ListMotion(M, "places"); _menuList = new ListMotion(M, "actions");
        _kb = new OnScreenKeyboard(Invalidate);
        IconCache.Changed += () => Later(Invalidate);
    }

    // ------------------------------------------------------------------ open / close

    // Picker mode: choosing a file for someone else (like a wallpaper). A on a matching file hands it back.
    string[]? _pickExts; Action<string>? _pickDone; string? _pickTitle;

    public void OpenPicker(string title, string[] exts, string? folder, Action<string> done)
    {
        _pickTitle = title; _pickExts = exts; _pickDone = done;
        _path = null; _entries.Clear();
        Open(folder);
    }

    public void Open(string? folder = null)
    {
        if (!Visible) { _back.Clear(); _forward.Clear(); }
        if (!Visible && _pickDone == null && _pickExts != null) { _pickExts = null; _pickTitle = null; }
        _places = Places();
        OpenScreen();
        if (folder != null && _pickTitle != null && !Directory.Exists(folder)) folder = null; // choosing a file: Home will do
        // Asked for nothing in particular it shows where you were, read again: files come and go while it's closed.
        if (folder == null && _search != null) { Reload(Cur?.Name); Watch(); }
        else Go(folder ?? _path, remember: false, selectName: folder == null ? Cur?.Name : null);
    }

    public override void CloseScreen()
    {
        bool picking = _pickTitle != null;
        _pickDone = null; _pickExts = null; _pickTitle = null;
        _menu = null; _kb.Close(); _kbDone = null;
        _watch?.Dispose(); _watch = null;
        if (_path != null) IconCache.ForgetFolder(_path);
        if (picking) { _path = null; _entries.Clear(); } // Files opens on its own Home next time, not where something was picked
        base.CloseScreen();
    }

    // ------------------------------------------------------------------ places and loading

    static List<Entry> Places()
    {
        var list = new List<Entry>();
        void K(string name, string? path, string glyph) { if (path != null && Directory.Exists(path)) list.Add(new Entry { Name = name, Path = path, IsDir = true, IsPlace = true, Glyph = glyph }); }
        list.Add(new Entry { Name = "Home", Path = "", IsPlace = true, Glyph = "\uE80F" });
        K("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE8FC");
        K("Downloads", KnownFolder("374DE290-123F-4565-9164-39C4925E467B"), "\uE896");
        K("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5");
        K("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uE91B");
        K("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "\uE8B2");
        K("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "\uEC4F");
        K("Captures", SC2Switcher.Shell.Capture.RecordingsFolder, "\uE714");
        list.Add(new Entry { Name = "Recycle Bin", Path = RecycleBin, IsPlace = true, Glyph = "\uE74D" });
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady) continue;
                var label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? "USB drive" : "Local Disk") : d.VolumeLabel;
                list.Add(new Entry
                {
                    Name = $"{label} ({d.Name.TrimEnd('\\')})", Free = Human(d.AvailableFreeSpace) + " free", Path = d.RootDirectory.FullName, IsDir = true, IsDrive = true, IsPlace = true,
                    Glyph = d.DriveType == DriveType.Removable ? "\uE88E" : d.DriveType == DriveType.Network ? "\uE8CE" : "\uEDA2",
                    Sub = $"{Human(d.AvailableFreeSpace)} free of {Human(d.TotalSize)}",
                    Used = d.TotalSize > 0 ? 1f - (float)d.AvailableFreeSpace / d.TotalSize : -1,
                });
            }
            catch { }
        }
        return list;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    static string? KnownFolder(string guid)
    {
        var g = new Guid(guid);
        if (SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
    }

    const string RecycleBin = "shell:RecycleBinFolder";
    bool InBin => _path == RecycleBin;

    void Go(string? path, bool remember = true, string? selectName = null)
    {
        if (path != null && path != RecycleBin && !Directory.Exists(path)) { Toast("That folder isn't there any more"); path = null; }
        if (_path != null && path != _path) IconCache.ForgetFolder(_path); // its pictures aren't needed any more
        if (remember && path != _path) { _back.Push(_path); _forward.Clear(); }
        _path = path;
        _search = null;
        _picked.Clear();
        _inSide = false;
        Reload(selectName);
        Watch();
    }

    void Reload(string? selectName = null)
    {
        if (_search != null) { Search(_search, selectName); return; } // results stay results: they're looked up again, not swapped for the folder
        int gen = ++_loadGen;
        var path = _path; bool hidden = _hidden; var sort = _sort; bool desc = _desc;
        if (path == null)
        {
            _places = Places();
            _entries = _places.Where(p => p.Path != "").ToList();
            AfterLoad(selectName);
            return;
        }
        _busy = "Loading…"; _problem = null;
        Task.Run(() => path == RecycleBin ? Binned(sort, desc) : List(path, hidden, sort, desc)).ContinueWith(t =>
        {
            if (gen != _loadGen || IsDisposed) return;
            BeginInvoke(() =>
            {
                if (gen != _loadGen) return;
                _busy = _jobs.LastOrDefault();
                if (t.IsFaulted && path != RecycleBin && !Directory.Exists(path)) { Gone(path); return; }
                if (t.IsFaulted) { _problem = t.Exception!.InnerException is UnauthorizedAccessException ? "Windows doesn't let you open this folder" : "This folder can't be read"; Toast("Can't open this folder: " + t.Exception!.InnerException?.Message); _entries = new(); }
                else _entries = t.Result;
                AfterLoad(selectName);
            });
        });
        Invalidate();
    }

    /// <summary>The folder that was open has been deleted, or its drive unplugged: on to the nearest one that's still there.</summary>
    void Gone(string path)
    {
        var up = System.IO.Path.GetDirectoryName(path.TrimEnd('\\'));
        while (up != null && !Directory.Exists(up)) up = System.IO.Path.GetDirectoryName(up);
        Go(up, remember: false);
        Toast("That folder isn't there any more");
    }

    void AfterLoad(string? selectName)
    {
        int i = selectName == null ? -1 : _entries.FindIndex(e => string.Equals(e.Name, selectName, StringComparison.OrdinalIgnoreCase));
        _sel = i >= 0 ? i : Math.Clamp(_sel, 0, Math.Max(0, _entries.Count - 1));
        if (selectName == null && i < 0) { _sel = 0; _grid.Reset(); }
        _cols = Pictures ? 3 : 5;
        Invalidate();
    }

    static readonly HashSet<string> Seen = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".heic", ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v" };
    static readonly HashSet<string> Films = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v" };
    static string Ext(Entry e) => System.IO.Path.GetExtension(e.Name);
    /// <summary>A folder of mostly pictures and videos gets large previews.</summary>
    bool Pictures => _thumbs && _entries.Count > 0 && _entries.Count(e => !e.IsDir && Seen.Contains(Ext(e))) * 2 >= _entries.Count;

    static List<Entry> List(string path, bool hidden, SortBy sort, bool desc)
    {
        using (var first = Directory.EnumerateFileSystemEntries(path).GetEnumerator()) first.MoveNext(); // says so when the folder is gone or not allowed; the lists below just stay empty
        var dir = new DirectoryInfo(path);
        var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = hidden ? 0 : FileAttributes.Hidden | FileAttributes.System };
        var dirs = dir.EnumerateDirectories("*", opts).Select(d => new Entry { Name = d.Name, Path = d.FullName, IsDir = true, Modified = d.LastWriteTime, Sub = When(d.LastWriteTime) });
        var files = dir.EnumerateFiles("*", opts).Select(f => new Entry { Name = f.Name, Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime, Sub = $"{When(f.LastWriteTime)}, {Human(f.Length)}" });
        return Sorted(dirs, sort, desc).Concat(Sorted(files, sort, desc)).ToList();
    }

    static List<Entry> Binned(SortBy sort, bool desc, string? with = null)
    {
        var all = Bin.List().Where(b => with == null || b.Name.Contains(with, StringComparison.CurrentCultureIgnoreCase))
            .Select(b => new Entry { Name = b.Name, Path = b.Path, IsDir = b.IsDir, Size = b.Size, Modified = b.Deleted, Sub = b.When.Length > 0 ? "Deleted " + b.When : b.From }).ToList();
        return Sorted(all.Where(e => e.IsDir), sort, desc).Concat(Sorted(all.Where(e => !e.IsDir), sort, desc)).ToList();
    }

    static string When(DateTime t)
    {
        int days = (DateTime.Today - t.Date).Days;
        return days == 0 ? "Today" : days == 1 ? "Yesterday" : days is > 1 and < 7 ? t.ToString("dddd") : t.Year == DateTime.Today.Year ? t.ToString("d MMM") : t.ToString("d MMM yyyy");
    }

    /// <summary>File Explorer's own order for names: "File 2" before "File 10".</summary>
    static readonly IComparer<string> ByName = Comparer<string>.Create(StrCmpLogicalW);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);

    static IEnumerable<Entry> Sorted(IEnumerable<Entry> e, SortBy sort, bool desc)
    {
        var cmp = ByName;
        IOrderedEnumerable<Entry> o = sort switch
        {
            SortBy.Date => e.OrderBy(x => x.Modified),
            SortBy.Size => e.OrderBy(x => x.Size),
            SortBy.Type => e.OrderBy(x => System.IO.Path.GetExtension(x.Name), cmp).ThenBy(x => x.Name, cmp),
            _ => e.OrderBy(x => x.Name, cmp),
        };
        return desc ? o.Reverse() : o;
    }

    void Watch()
    {
        _watch?.Dispose(); _watch = null;
        if (_path == null || InBin) return;
        try
        {
            _watch = new FileSystemWatcher(_path) { IncludeSubdirectories = false, EnableRaisingEvents = true };
            long last = 0;
            FileSystemEventHandler h = (_, _) =>
            {
                long now = Environment.TickCount64;
                if (now - last < 400) return; last = now;
                if (!Visible) return;
                try { BeginInvoke(async () => { await Task.Delay(300); if (_search == null) { IconCache.ForgetFolder(_path ?? ""); Reload(_entries.ElementAtOrDefault(_sel)?.Name); } }); } catch { }
            };
            _watch.Created += h; _watch.Deleted += h; _watch.Changed += h; _watch.Renamed += (s, e) => h(s, e);
            _watch.Error += (_, _) => Later(() => { if (_search == null) Reload(Cur?.Name); }); // the folder itself went away
        }
        catch { }
    }

    const int MostHits = 500;

    void Search(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        _picked.Clear(); // what was selected is out of sight now, so no action may land on it
        Search(text, null);
    }

    void Search(string text, string? selectName)
    {
        var root = _path ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _search = text; _busy = $"Searching for \"{text}\"…";
        int gen = ++_loadGen;
        bool hidden = _hidden; var sort = _sort; bool desc = _desc;
        Task.Run(() =>
        {
            if (root == RecycleBin) return Binned(sort, desc, text);
            var opts = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, AttributesToSkip = hidden ? 0 : FileAttributes.Hidden | FileAttributes.System };
            var hits = new List<Entry>();
            foreach (var p in Directory.EnumerateFileSystemEntries(root, "*" + text + "*", opts))
            {
                bool isDir = Directory.Exists(p);
                var hit = new Entry { Name = System.IO.Path.GetFileName(p), Path = p, IsDir = isDir, Sub = System.IO.Path.GetDirectoryName(p) ?? "" };
                try { hit.Modified = File.GetLastWriteTime(p); if (!isDir) hit.Size = new FileInfo(p).Length; } catch { } // for Sort by
                hits.Add(hit);
                if (hits.Count >= MostHits || gen != _loadGen) break;
            }
            return Sorted(hits.Where(h => h.IsDir), sort, desc).Concat(Sorted(hits.Where(h => !h.IsDir), sort, desc)).ToList();
        }).ContinueWith(t =>
        {
            if (gen != _loadGen || IsDisposed) return;
            BeginInvoke(() =>
            {
                if (gen != _loadGen) return; // another folder was opened meanwhile
                _busy = _jobs.LastOrDefault(); _entries = t.IsFaulted ? new() : t.Result; _cols = 5;
                // names repeat across folders: stay where the cursor was if that still fits, before looking for the name elsewhere
                int at = Math.Clamp(_sel, 0, Math.Max(0, _entries.Count - 1));
                int named = selectName == null || Cur?.Name == selectName ? -1 : _entries.FindIndex(e => e.Name.Equals(selectName, StringComparison.OrdinalIgnoreCase));
                _sel = selectName == null ? 0 : named >= 0 ? named : at;
                if (selectName == null) { _grid.Reset(); if (_entries.Count == 0) Toast("Nothing found"); }
                Invalidate();
            });
        });
        Invalidate();
    }

    // ------------------------------------------------------------------ navigation

    Entry? Cur => _sel >= 0 && _sel < _entries.Count ? _entries[_sel] : null;

    protected override OnScreenKeyboard? Typing => _kb;

    public override void Nav(NavKey k)
    {
        if (AskNav(k)) return;
        if (_kb.IsOpen) { var r = _kb.Nav(k); if (r != null) { var d = _kbDone; _kbDone = null; d?.Invoke(r); } Invalidate(); return; }
        if (_menu != null) { MenuNav(k); Invalidate(); return; }
        if (_inSide) { SideNav(k); Invalidate(); return; }

        int old = _sel, n = _entries.Count;
        switch (k)
        {
            case NavKey.Left: if (_sel % _cols == 0) { _inSide = true; _side = Math.Max(0, _places.FindIndex(p => p.Path == (_path ?? ""))); } else _sel--; break;
            case NavKey.Right: if (_sel + 1 < n && (_sel + 1) % _cols != 0) _sel++; break;
            case NavKey.Up: if (_cols == 1) _sel = Kit.Step(_sel, -1, n); else if (_sel - _cols >= 0) _sel -= _cols; break;
            case NavKey.Down: if (_cols == 1) _sel = Kit.Step(_sel, 1, n); else if (_sel + _cols < n) _sel += _cols; else if (n > 0 && _sel / _cols < (n - 1) / _cols) _sel = n - 1; break;
            case NavKey.LB: _sel = Math.Max(0, _sel - _cols * 3); break;
            case NavKey.RB: _sel = Math.Min(Math.Max(0, n - 1), _sel + _cols * 3); break;
            case NavKey.A: OpenEntry(Cur); break;
            case NavKey.Y: if (Cur is { IsPlace: false } y) { if (!_picked.Remove(y.Path)) _picked.Add(y.Path); if (_sel + 1 < n) _sel++; } break;
            case NavKey.X: ShowActions(); break;
            case NavKey.Menu: ShowViewMenu(); break;
            case NavKey.View: AskSearch(); break;
            case NavKey.QAM: UpFolder(); break;
            case NavKey.B: Back(); break;
        }
        if (old != _sel) _engine.Haptic();
        Invalidate();
    }

    void SideNav(NavKey k)
    {
        switch (k)
        {
            case NavKey.Up: case NavKey.Down: { int s = Kit.Step(_side, k == NavKey.Down ? 1 : -1, _places.Count); if (s != _side) { _side = s; _engine.Haptic(); } } break;
            case NavKey.Right: _inSide = false; break;
            case NavKey.A: var p = _places[_side]; Go(p.Path == "" ? null : p.Path); break;
            case NavKey.B: CloseScreen(); break;
            case NavKey.Menu: ShowViewMenu(); break;
            case NavKey.View: AskSearch(); break;
        }
    }

    void AskSearch() => AskText(_path == null ? "Search your files" : InBin ? "Search the Recycle Bin" : "Search in " + System.IO.Path.GetFileName(_path.TrimEnd('\\')), "", text => { _inSide = false; Search(text); });

    /// <summary>B: undo a selection or search, else go back to the folder you were in before, else close.
    /// Opened straight into a folder (an app or game asked for it), the first B closes it.</summary>
    void Back()
    {
        if (_picked.Count > 0) { _picked.Clear(); return; }
        if (_search != null) { _search = null; Reload(); return; }
        if (_back.Count == 0) { CloseScreen(); return; }
        var from = _path;
        var prev = _back.Pop();
        _forward.Push(_path);
        Go(prev, remember: false, selectName: from == null || from == RecycleBin ? null : System.IO.Path.GetFileName(from.TrimEnd('\\')));
    }

    void UpFolder()
    {
        if (_path == null) return;
        if (InBin) { Go(null); return; }
        var parent = Directory.GetParent(_path.TrimEnd('\\') + (_path.EndsWith(":\\") ? "\\" : ""))?.FullName;
        if (_path.Length <= 3) parent = null; // drive root → Home
        var from = System.IO.Path.GetFileName(_path.TrimEnd('\\'));
        Go(parent, selectName: parent == null ? null : from);
    }

    void OpenEntry(Entry? e)
    {
        if (e == null) return;
        if (e.IsPlace && e.Path == RecycleBin) { Go(RecycleBin); return; }
        if (InBin) { ShowActions(); return; }
        if (e.IsDir) { Go(e.Path); return; }
        if (_pickDone != null)
        {
            if (_pickExts != null && !_pickExts.Contains(System.IO.Path.GetExtension(e.Path), StringComparer.OrdinalIgnoreCase)) { Toast("Pick a " + string.Join(", ", _pickExts.Select(x => x.TrimStart('.').ToUpperInvariant())) + " file"); return; }
            var done = _pickDone; _engine.Haptic();
            CloseScreen();
            done(e.Path);
            return;
        }
        _engine.Haptic();
        ShellMode.Launch(e.Path, "", System.IO.Path.GetDirectoryName(e.Path));
        Toast("Opening " + e.Name);
    }

    static void OpenInExplorer(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", string.IsNullOrEmpty(path) ? "" : "\"" + path + "\"") { UseShellExecute = false }); } catch { }
    }

    // ------------------------------------------------------------------ actions

    List<string> Targets() => _picked.Count > 0 ? _picked.ToList() : Cur is { IsPlace: false } c ? new() { c.Path } : new();

    bool GameMode => _engine.Config.ShellMode;

    void ShowActions()
    {
        var t = Targets();
        var items = new List<MenuItem>();
        if (InBin)
        {
            if (t.Count > 0) items.Add(new MenuItem { Title = "Restore", Glyph = "\uE7A7", Hue = Hue.Green, Run = () => { _picked.Clear(); Busy("Restoring…", () => Said("Restored", Bin.Restore(t), t.Count)); } });
            if (t.Count > 0) items.Add(new MenuItem { Title = "Delete forever", Glyph = "\uE74D", Hue = Hue.Red, Danger = true, Run = () => BinDelete(t) });
            if (_entries.Count > 0) items.Add(new MenuItem { Title = "Empty Recycle Bin", Glyph = "\uE74D", Hue = Hue.Red, Danger = true, Run = () => Busy("Emptying…", () => { Bin.Empty(); return "Recycle Bin emptied"; }) });
            if (t.Count > 0) items.Add(new MenuItem { Title = "Select all", Glyph = "\uE8B3", Hue = Hue.Blue, Run = () => { foreach (var e in _entries) _picked.Add(e.Path); } });
            _menu = items; _menuTitle = t.Count == 1 ? _entries.Find(e => e.Path == t[0])?.Name ?? "Recycle Bin" : t.Count > 1 ? $"{t.Count} items" : "Recycle Bin"; _menuSel = 0;
            if (items.Count == 0) { _menu = null; Toast("The Recycle Bin is empty"); }
            return;
        }
        var one = t.Count == 1 ? t[0] : null;
        bool oneFile = one != null && File.Exists(one);
        string label = t.Count == 0 ? "This folder" : t.Count == 1 ? System.IO.Path.GetFileName(one!.TrimEnd('\\')) : $"{t.Count} items";
        if (one != null) items.Add(new MenuItem { Title = "Open", Glyph = "\uE768", Hue = Hue.Green, Run = () => OpenEntry(Cur?.Path == one ? Cur : new Entry { Path = one, IsDir = Directory.Exists(one), Name = System.IO.Path.GetFileName(one) }) });
        if (oneFile) items.Add(new MenuItem { Title = "Open with…", Glyph = "\uE7AC", Hue = Hue.Teal, Run = () => Run("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + one) });
        if (t.Count > 0)
        {
            items.Add(new MenuItem { Title = "Copy", Glyph = "\uE8C8", Hue = Hue.Blue, Run = () => SetClip(t, false) });
            items.Add(new MenuItem { Title = "Cut", Glyph = "\uE8C6", Hue = Hue.Amber, Run = () => SetClip(t, true) });
        }
        if (_path != null && Clip().Items.Count > 0) items.Add(new MenuItem { Title = $"Paste here", Glyph = "\uE77F", Hue = Hue.Pink, Run = Paste });
        if (one != null) items.Add(new MenuItem { Title = "Rename", Glyph = "\uE8AC", Hue = Hue.Teal, Run = () => Rename(one) });
        if (t.Count > 0)
        {
            bool bin = t.All(Recycler.HasBin); // without one, Delete asks a question of its own
            items.Add(new MenuItem { Title = bin ? "Delete" : "Delete forever", Sub = bin ? "To the Recycle Bin" : "This drive has no Recycle Bin", Glyph = "\uE74D", Hue = Hue.Red, Run = () => Delete(t), Danger = bin });
        }
        if (_path != null) items.Add(new MenuItem { Title = "New folder", Glyph = "\uE8F4", Hue = Hue.Amber, Run = NewFolder });
        if (t.Count > 0 && _path != null) items.Add(new MenuItem { Title = "Compress to zip", Glyph = "\uF020", Hue = Hue.Violet, Run = () => Zip(t) });
        if (oneFile && one!.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) items.Add(new MenuItem { Title = "Extract all", Glyph = "\uF020", Hue = Hue.Violet, Run = () => Unzip(one) });
        if (one != null && !Directory.Exists(one)) items.Add(new MenuItem { Title = "Add to Games on Home", Glyph = "\uE7FC", Hue = Hue.Green, Run = () => { _addGame(System.IO.Path.GetFileNameWithoutExtension(one), one); Toast("Added to Games"); } });
        if (t.Count > 0) items.Add(new MenuItem { Title = "Select all", Glyph = "\uE8B3", Hue = Hue.Blue, Run = () => { foreach (var e in _entries) if (!e.IsPlace) _picked.Add(e.Path); } });
        if (t.Count > 0) items.Add(new MenuItem { Title = "Copy path", Glyph = "\uE71B", Hue = Hue.Grey, Run = () => { try { Clipboard.SetText(string.Join(Environment.NewLine, t)); Toast("Path copied"); } catch { } } });
        if (one != null || _path != null) items.Add(new MenuItem { Title = "Properties", Glyph = "\uE946", Hue = Hue.Grey, Run = () => ShowProperties(one ?? _path!) });
        if (!GameMode) items.Add(new MenuItem { Title = "Open in Windows File Explorer", Glyph = "\uE838", Hue = Hue.Grey, Run = () => OpenInExplorer(one != null ? "/select," + one : _path ?? "") });
        if (items.Count == 0) return; // on Files' own Home there's nothing to do with a place but open it
        _menu = items; _menuTitle = label; _menuSel = 0;
    }

    void BinDelete(List<string> items) { _picked.Clear(); Busy("Deleting…", () => Said("Deleted", Bin.Delete(items), items.Count)); }

    static string Said(string did, int n, int of) => n == of ? $"{did} {n} item{(n == 1 ? "" : "s")}" : $"{did} {n} of {of}. Windows wouldn't let go of the rest";

    void ShowViewMenu()
    {
        _menuTitle = "View";
        _menu = new()
        {
            new MenuItem { Title = "Sort by", Glyph = "\uE8CB", Hue = Hue.Blue, Value = _sort.ToString(), Run = () => { _sort = (SortBy)(((int)_sort + 1) % 4); Reload(); ShowViewMenu(); } },
            new MenuItem { Title = "Reverse order", Glyph = "\uE74B", Hue = Hue.Teal, On = _desc, Run = () => { _desc = !_desc; Reload(); ShowViewMenu(); } },
            new MenuItem { Title = "Hidden files", Glyph = "\uE890", Hue = Hue.Violet, On = _hidden, Run = () => { _hidden = !_hidden; Reload(); ShowViewMenu(); } },
            new MenuItem { Title = "Previews", Glyph = "\uEB9F", Hue = Hue.Pink, On = _thumbs, Run = () => { _thumbs = !_thumbs; _cols = Pictures ? 3 : 5; ShowViewMenu(); } },
            new MenuItem { Title = "Up one folder", Glyph = "\uE74A", Hue = Hue.Amber, Run = () => { _menu = null; UpFolder(); } },
            new MenuItem { Title = "Refresh", Glyph = "\uE72C", Hue = Hue.Green, Run = () => { _menu = null; if (_path != null) IconCache.ForgetFolder(_path); Reload(); } },
        };
        if (_forward.Count > 0) _menu.Add(new MenuItem { Title = "Forward again", Glyph = "\uE72A", Hue = Hue.Grey, Run = () => { _menu = null; _back.Push(_path); var p = _forward.Pop(); Go(p, remember: false); } });
        _menuSel = Math.Min(_menuSel, _menu.Count - 1);
    }

    void MenuNav(NavKey k)
    {
        var m = _menu!;
        switch (k)
        {
            case NavKey.Up: _menuSel = (_menuSel - 1 + m.Count) % m.Count; _engine.Haptic(); break;
            case NavKey.Down: _menuSel = (_menuSel + 1) % m.Count; _engine.Haptic(); break;
            case NavKey.B: case NavKey.X when _menuTitle != "View": case NavKey.Menu when _menuTitle == "View": _menu = null; break;
            case NavKey.A:
                var it = m[_menuSel];
                if (it.Info) { _menu = null; break; }
                if (it.Danger)
                {
                    long now = Environment.TickCount64;
                    if (_armed != it || now > _armedUntil) { _armed = it; _armedUntil = now + 3000; Toast("Press " + Kit.Say("A") + " again to " + it.Title.ToLowerInvariant()); return; }
                    _armed = null;
                }
                var before = _menu;
                _engine.Haptic();
                try { it.Run(); } catch (Exception e) { Toast(e.Message); }
                if (ReferenceEquals(_menu, before) && _menuTitle != "View") _menu = null;
                break;
        }
    }

    void SetClip(List<string> items, bool cut)
    {
        if (items.Count == 0) return;
        ToClipboard(items, cut);
        _picked.Clear();
        Toast((cut ? "Cut " : "Copied ") + (items.Count == 1 ? System.IO.Path.GetFileName(items[0].TrimEnd('\\')) : $"{items.Count} items"));
    }

    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

    /// <summary>What Paste would paste: ours, or whatever was copied or cut in another program since.</summary>
    (List<string> Items, bool Cut) Clip()
    {
        if (OursReady) return (_clip, _clipCut);
        _clip = new();
        try
        {
            var data = Clipboard.GetDataObject();
            if (data?.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return (_clip, false);
            var effect = new byte[4];
            // File Explorer marks files that were cut with 2 (move) alone
            bool cut = data.GetData("Preferred DropEffect") is MemoryStream m && m.Read(effect, 0, 4) == 4 && (BitConverter.ToInt32(effect) & 3) == 2;
            return (files.ToList(), cut);
        }
        catch { return (_clip, false); }
    }
    bool OursReady => _clip.Count > 0 && GetClipboardSequenceNumber() == _clipSeq;

    void ToClipboard(List<string> items, bool cut)
    {
        _clip = items; _clipCut = cut;
        try
        {
            var data = new DataObject();
            var sc = new System.Collections.Specialized.StringCollection(); sc.AddRange(items.ToArray());
            data.SetFileDropList(sc);
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
            Clipboard.SetDataObject(data, true);
        }
        catch { }
        _clipSeq = GetClipboardSequenceNumber();
    }

    void Paste()
    {
        var (src, cut) = Clip();
        var dest = _path!;
        if (src.Count == 0) return;
        Busy(cut ? "Moving…" : "Copying…", () =>
        {
            var left = new List<string>(src); // what still has to move, so trying again after a problem goes on from there
            try { foreach (var s in src) { One(s); left.Remove(s); } }
            catch (Exception e) when (cut && left.Count < src.Count)
            {
                throw new IOException($"{src.Count - left.Count} of {src.Count} moved. {e.Message} Paste again to move the rest.", e);
            }
            finally { if (cut) try { BeginInvoke(() => Moved(src, left)); } catch { } }
            return cut ? "Moved" : "Pasted";

            void One(string s)
            {
                var name = System.IO.Path.GetFileName(s.TrimEnd('\\'));
                bool sameFolder = string.Equals(System.IO.Path.GetDirectoryName(s.TrimEnd('\\'))?.TrimEnd('\\'), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                if (cut && sameFolder) return;
                var target = Unique(dest, name);
                bool dir = Directory.Exists(s);
                if (cut && string.Equals(System.IO.Path.GetPathRoot(s), System.IO.Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase))
                {
                    if (dir) Directory.Move(s, target); else File.Move(s, target);
                }
                else
                {
                    if (dir) FileSystem.CopyDirectory(s, target, UIOption.OnlyErrorDialogs);
                    else FileSystem.CopyFile(s, target, UIOption.OnlyErrorDialogs);
                    if (!cut) return;
                    // To another drive: the original goes for good, as in File Explorer (in the bin it would still take its space),
                    // but only once the copy is known to be complete.
                    if (!SameContents(s, target)) throw new IOException($"Not all of {name} could be copied, so the original stays.");
                    if (dir) FileSystem.DeleteDirectory(s, UIOption.OnlyErrorDialogs, RecycleOption.DeletePermanently); else FileSystem.DeleteFile(s, UIOption.OnlyErrorDialogs, RecycleOption.DeletePermanently);
                }
            }
        });
    }

    /// <summary>True when every file and folder of one is also in the other, at the same size.</summary>
    static bool SameContents(string from, string to)
    {
        if (File.Exists(from)) return File.Exists(to) && new FileInfo(from).Length == new FileInfo(to).Length;
        foreach (var e in new DirectoryInfo(from).EnumerateFileSystemInfos("*", System.IO.SearchOption.AllDirectories))
        {
            var there = System.IO.Path.Combine(to, System.IO.Path.GetRelativePath(from, e.FullName));
            if (e is FileInfo f ? !File.Exists(there) || new FileInfo(there).Length != f.Length : !Directory.Exists(there)) return false;
        }
        return Directory.Exists(to);
    }

    /// <summary>After a move: only what didn't make it stays ready to paste, in Windows' clipboard too.</summary>
    void Moved(List<string> src, List<string> left)
    {
        if (!Clip().Items.SequenceEqual(src)) return; // something else was copied meanwhile
        _clip = new();
        if (left.Count > 0) ToClipboard(left, true); else try { Clipboard.Clear(); } catch { }
    }

    static string Unique(string dir, string name)
    {
        var p = System.IO.Path.Combine(dir, name);
        if (!File.Exists(p) && !Directory.Exists(p)) return p;
        var stem = System.IO.Path.GetFileNameWithoutExtension(name); var ext = System.IO.Path.GetExtension(name);
        if (Directory.Exists(System.IO.Path.Combine(dir, name))) { stem = name; ext = ""; }
        for (int i = 1; ; i++)
        {
            p = System.IO.Path.Combine(dir, i == 1 ? $"{stem} - Copy{ext}" : $"{stem} - Copy ({i}){ext}");
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
        }
    }

    void Rename(string path)
    {
        var name = System.IO.Path.GetFileName(path.TrimEnd('\\'));
        AskText("Rename " + name, name, text =>
        {
            text = text.Trim();
            bool file = !Directory.Exists(path);
            if (file && text.Length > 0) text = FileNameRule.KeepType(name, text);
            if (text.Length == 0 || text == name) return;
            if (FileNameRule.Problem(text) is { } wrong) { Toast(wrong); return; }
            if (!file || FileNameRule.SameType(name, text)) To(text);
            else Ask("Change the type of file?", $"{text} may not open any more", "Change it", () => To(text));
        });

        void To(string text)
        {
            var target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path.TrimEnd('\\'))!, text);
            try
            {
                if (Directory.Exists(path)) Directory.Move(path, target); else File.Move(path, target);
                Reload(text);
            }
            catch (Exception e) { Toast("Couldn't rename: " + e.Message); }
        }
    }

    void Delete(List<string> items)
    {
        if (items.All(Recycler.HasBin)) { Delete(items, forGood: false); return; }
        Ask(items.Count == 1 ? "Delete it forever?" : $"Delete {items.Count} items forever?", "This drive has no Recycle Bin, so this can't be undone", "Delete forever", () => Delete(items, forGood: true));
    }

    void Delete(List<string> items, bool forGood)
    {
        var owner = Handle;
        Busy(forGood ? "Deleting…" : "Moving to the Recycle Bin…", () => Recycler.Delete(items, forGood, owner));
        _picked.Clear();
    }

    void NewFolder()
    {
        var dir = _path!;
        AskText("Name the new folder", "New folder", text =>
        {
            text = text.Trim();
            if (text.Length == 0) return;
            if (FileNameRule.Problem(text) is { } wrong) { Toast(wrong); return; }
            var p = System.IO.Path.Combine(dir, text);
            if (Directory.Exists(p) || File.Exists(p)) { Toast($"There's already something called {text} here"); Reload(text); return; }
            try { Directory.CreateDirectory(p); Reload(text); } catch (Exception e) { Toast(e.Message); }
        });
    }

    void Zip(List<string> items)
    {
        var dest = _path!;
        var first = items[0].TrimEnd('\\');
        // only a file has a type to leave out: a folder called "Game v1.2" makes "Game v1.2.zip"
        var baseName = items.Count > 1 ? System.IO.Path.GetFileName(dest.TrimEnd('\\')) : File.Exists(first) ? System.IO.Path.GetFileNameWithoutExtension(first) : System.IO.Path.GetFileName(first);
        if (baseName.Length == 0) baseName = "Files"; // the top of a drive has no name
        Busy("Compressing…", () =>
        {
            var zipPath = Unique(dest, baseName + ".zip");
            ZipMaker.Make(zipPath, items);
            return "Made " + System.IO.Path.GetFileName(zipPath);
        });
    }

    void Unzip(string zip)
    {
        var dir = Unique(System.IO.Path.GetDirectoryName(zip)!, System.IO.Path.GetFileNameWithoutExtension(zip));
        Busy("Extracting…", () =>
        {
            try { ZipFile.ExtractToDirectory(zip, dir); }
            catch { try { Directory.Delete(dir, true); } catch { } throw; } // no folder that looks complete but isn't
            return "Extracted to " + System.IO.Path.GetFileName(dir);
        });
    }

    static int _working;
    /// <summary>Files is copying, moving, deleting or (un)zipping, also when another screen is in front.</summary>
    public static bool Working => Volatile.Read(ref _working) > 0;

    void Busy(string what, Func<string> work)
    {
        _jobs.Add(what);
        _busy = what; Invalidate();
        Interlocked.Increment(ref _working);
        Task.Run(() => { try { return work(); } finally { Interlocked.Decrement(ref _working); } }).ContinueWith(t =>
        {
            if (IsDisposed) return;
            BeginInvoke(() =>
            {
                _jobs.Remove(what); _busy = _jobs.LastOrDefault();
                Toast(t.IsFaulted ? "Couldn't finish: " + (t.Exception!.InnerException?.Message ?? "error") : t.Result);
                if (_path != null) IconCache.ForgetFolder(_path);
                Reload(Cur?.Name);
            });
        });
    }

    void AskText(string prompt, string start, Action<string> done)
    {
        _menu = null;
        _kb.Open(prompt, start);
        _kbDone = done; M.From("kb", 0);
        Invalidate();
    }

    static void Run(string exe, string args) { try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }); } catch { } }

    /// <summary>Details in a panel of our own (the Windows properties window isn't controller friendly).</summary>
    void ShowProperties(string path)
    {
        var items = new List<MenuItem>();
        void L(string title, string text) => items.Add(new MenuItem { Title = title, Sub = text, Info = true });
        try
        {
            if (Directory.Exists(path))
            {
                var d = new DirectoryInfo(path);
                L("Where", d.FullName);
                L("Changed", d.LastWriteTime.ToString("g"));
                L("Made", d.CreationTime.ToString("g"));
                L("Size", "Adding it up");
                var title = d.Name.Length > 0 ? d.Name : d.FullName;
                var size = items[^1];
                Task.Run(() =>
                {
                    long bytes = 0; int files = 0, dirs = 0; bool more = false;
                    var o = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, AttributesToSkip = 0 };
                    foreach (var f in d.EnumerateFileSystemInfos("*", o)) { if (f is FileInfo fi) { bytes += fi.Length; files++; } else dirs++; if (more = files >= 300000) break; }
                    return (more ? "More than " : "") + $"{Human(bytes)}, {files:N0} files in {dirs:N0} folders";
                }).ContinueWith(t => Later(() => { size.Sub = t.IsCompletedSuccessfully ? t.Result : "Couldn't read everything"; Invalidate(); }));
                _menu = items; _menuTitle = title; _menuSel = 0;
            }
            else
            {
                var fi = new FileInfo(path);
                L("Kind", fi.Extension.Length > 0 ? fi.Extension.TrimStart('.').ToUpperInvariant() + " file" : "File");
                L("Size", Human(fi.Length));
                L("Where", fi.DirectoryName ?? "");
                L("Changed", fi.LastWriteTime.ToString("g"));
                L("Made", fi.CreationTime.ToString("g"));
                if (fi.IsReadOnly) L("Read-only", "It can't be changed");
                if (fi.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)) { var v = FileVersionInfo.GetVersionInfo(path); if (!string.IsNullOrEmpty(v.FileDescription)) L(v.FileDescription, "Version " + v.ProductVersion); }
                _menu = items; _menuTitle = fi.Name; _menuSel = 0;
            }
        }
        catch (Exception e) { Toast(e.Message); }
    }

    static string Human(long b)
    {
        string[] u = { "bytes", "KB", "MB", "GB", "TB" };
        double v = b; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{b} bytes" : $"{v:0.#} {u[i]}";
    }

    // ------------------------------------------------------------------ keyboard and mouse

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_kb.IsOpen || Asking) { base.OnKeyDown(e); return; }   // typing a name or answering a question: the shared rules (letters, Space, Backspace) apply, not Files' own keys
        // In the Recycle Bin these would work on Windows' own files behind the items, and break Restore.
        if (InBin && (e.KeyCode == Keys.F2 || e.Control && e.KeyCode is Keys.C or Keys.X or Keys.V)) return;
        if (InBin && e.KeyCode == Keys.Delete)
        {
            var t = Targets();
            if (t.Count > 0) Ask(t.Count == 1 ? "Delete it forever?" : $"Delete {t.Count} items forever?", "This can't be undone", "Delete forever", () => BinDelete(t));
            return;
        }
        if (e.Control && e.KeyCode == Keys.C && !_kb.IsOpen) { SetClip(Targets(), false); return; }
        if (e.Control && e.KeyCode == Keys.X && !_kb.IsOpen) { SetClip(Targets(), true); return; }
        if (e.Control && e.KeyCode == Keys.V && !_kb.IsOpen && _path != null) { Paste(); return; }
        if (e.KeyCode == Keys.F2 && Cur is { IsPlace: false } c) { Rename(c.Path); return; }
        if (e.KeyCode == Keys.Delete && !_kb.IsOpen && Targets().Count > 0) { Delete(Targets()); return; }
        NavKey? k = e.KeyCode switch
        {
            Keys.Left => NavKey.Left, Keys.Right => NavKey.Right, Keys.Up => NavKey.Up, Keys.Down => NavKey.Down,
            Keys.Enter => NavKey.A, Keys.Escape or Keys.Back => NavKey.B, Keys.Apps => NavKey.X, Keys.Space => NavKey.Y,
            Keys.PageUp => NavKey.LB, Keys.PageDown => NavKey.RB, Keys.F3 => NavKey.View, _ => null,
        };
        if (k is { } kk) Nav(kk);
    }

    /// <summary>On a file or folder a right click opens its actions; anywhere else it goes back.</summary>
    protected override bool RightClickBack
    {
        get { var p = PointToClient(MousePosition); return _kb.IsOpen || _menu != null || !_hits.Any(h => h.R.Contains(p)); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (_kb.IsOpen)
        {
            if (_kb.Click(e.Location) && !_kb.IsOpen) { var d = _kbDone; _kbDone = null; d?.Invoke(_kb.Text); } // Enter, like in Nav
            Invalidate(); return;
        }
        if (_menu != null)
        {
            foreach (var (r, i) in _menuHits) if (r.Contains(e.Location)) { _menuSel = i; MenuNav(NavKey.A); Invalidate(); return; }
            if (e.X < Width - 590 * U) { _menu = null; Invalidate(); }
            return;
        }
        foreach (var (r, i) in _sideHits) if (r.Contains(e.Location) && _rows[i] >= 0) { _side = _rows[i]; _inSide = true; SideNav(NavKey.A); Invalidate(); return; }
        foreach (var (r, i) in _hits) if (r.Contains(e.Location)) { _inSide = false; _sel = i; if (e.Button == MouseButtons.Right) ShowActions(); Invalidate(); return; }
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (_kb.IsOpen) { OnMouseClick(e); return; }
        if (_menu != null) return;
        foreach (var (r, i) in _hits) if (i == _sel && r.Contains(e.Location)) { OpenEntry(Cur); return; }
    }
    protected override void OnMouseWheel(MouseEventArgs e) => Nav(e.Delta > 0 ? NavKey.Up : NavKey.Down);

    // ------------------------------------------------------------------ paint

    static Hue HueOf(Entry e) => e.Name switch
    {
        "Home" => Hue.Green, "Desktop" => Hue.Blue, "Downloads" => Hue.Teal, "Documents" => Hue.Amber, "Pictures" => Hue.Pink, "Videos" => Hue.Violet, "Music" => Hue.Green, "Captures" => Hue.Red,
        _ => e.IsDrive ? Hue.Violet : e.IsPlace ? Hue.Grey : e.IsDir ? Hue.Amber : Films.Contains(Ext(e)) ? Hue.Pink : Hue.Blue,
    };

    readonly List<int> _rows = new(); // which place each row on the left is; -1 for a group's name

    void DrawPlaces(Graphics g, float u)
    {
        var rows = new List<RowLook>(); _rows.Clear();
        for (int i = 0; i < _places.Count; i++)
        {
            var p = _places[i];
            if (p.IsDrive && (i == 0 || !_places[i - 1].IsDrive)) { rows.Add(new RowLook { Header = "Drives" }); _rows.Add(-1); }
            bool here = _search == null && (p.Path == (_path ?? "") || p.IsPlace && !p.IsDrive && p.Path.Length > 3 && _path != null && p.Path.TrimEnd('\\').Equals(_path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            var look = new RowLook { Title = p.Name, Sub = p.IsDrive ? p.Free : "", Glyph = p.Glyph, Hue = HueOf(p), Key = p.Path, Height = p.IsDrive ? 84 : 72 };
            var drawn = look;
            look.Paint = (gg, r, f) =>
            {
                if (here && f < 1) Theme.Fill(gg, RectangleF.Inflate(r, 0, -3 * u), 16 * u * Theme.L.Corner, Theme.Fade(Theme.L.Well, 1 - f));
                Kit.Row(gg, r, u, drawn, f, M, 50, 28, 23);
            };
            rows.Add(look); _rows.Add(i);
        }
        Kit.List(g, u, _sideList, M, new RectangleF(70 * u, 180 * u, 470 * u, Height - 300 * u), rows, Math.Max(0, _rows.IndexOf(_inSide ? _side : Math.Max(0, _places.FindIndex(p => p.Path == (_path ?? ""))))), _sideHits, 72, 16, _inSide);
    }

    void DrawEntry(Graphics g, RectangleF r, float u, float f, Entry e)
    {
        if (_inSide) f = 0;
        bool big = _cols == 3;
        var tr = new RectangleF(r.X, r.Y, r.Width, (big ? 212 : 150) * u);
        bool picked = _picked.Contains(e.Path);
        Image? img = e.IsPlace ? null : IconCache.GetFile(e.Path, _thumbs && !e.IsDir);
        var glyph = e.Glyph.Length > 0 ? e.Glyph : e.IsDir ? "\uE8B7" : Films.Contains(Ext(e)) ? "\uE8B2" : Seen.Contains(Ext(e)) ? "\uE91B" : "\uE7C3";
        if (img != null && _thumbs && !e.IsDir && Seen.Contains(Ext(e)) && img.Width != img.Height)
        {
            // a picture fills its card
            tr = RectangleF.Inflate(tr, tr.Width * 0.03f * f, tr.Height * 0.03f * f);
            float k = Math.Max(tr.Width / img.Width, tr.Height / img.Height);
            float sw = tr.Width / k, sh = tr.Height / k;
            Theme.Fill(g, tr, 12 * u, Theme.Tile);
            using var clip = Theme.Round(tr, 12 * u);
            var st = g.Save(); g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            try { g.DrawImage(img, tr, new RectangleF((img.Width - sw) / 2, (img.Height - sh) / 2, sw, sh), GraphicsUnit.Pixel); } catch { }
            g.Restore(st);
            if (Films.Contains(Ext(e)))
            {
                float d = 64 * u; var pr = new RectangleF(tr.X + (tr.Width - d) / 2, tr.Y + (tr.Height - d) / 2, d, d);
                Theme.Dot_(g, pr.X + d / 2, pr.Y + d / 2, d / 2, Color.FromArgb(170, 0, 0, 0));
                Theme.Pic(g, "\uE768", 32 * u, Color.White, pr);
            }
            if (f > 0) Kit.CoverEdge(g, tr, u, f, 12);
        }
        else
        {
            // our own pictures for folders and places, the file's own icon for everything else
            Kit.Tile(g, tr, u, f, HueOf(e), glyph, e.IsDir ? null : img, big ? 0.4f : 0.5f);
            if (e.Used >= 0) Kit.Slider(g, new RectangleF(tr.X + 28 * u, tr.Bottom - 26 * u, tr.Width - 56 * u, 8 * u), e.Used, f, false);
        }
        if (picked)
        {
            Theme.Ring(g, RectangleF.Inflate(tr, 3 * u, 3 * u), 16 * u * Theme.L.Corner, Theme.L.Go, 5 * u);
            Theme.Dot_(g, tr.Right - 30 * u, tr.Y + 30 * u, 20 * u, Theme.L.GoDeep);
            Theme.Pic(g, "\uE73E", 24 * u, Color.White, new RectangleF(tr.Right - 50 * u, tr.Y + 10 * u, 40 * u, 40 * u));
        }
        float ty = tr.Bottom + (12 + 4 * f) * u;
        Theme.Line(g, e.Name, Theme.T((big ? 28 : 25) * u, true), Theme.Mix(Theme.L.Text, Theme.L.Lit, f), new RectangleF(r.X, ty, r.Width, 36 * u));
        Theme.Line(g, e.IsDrive ? e.Free : e.Sub, Theme.T(23 * u), Theme.L.Mist, new RectangleF(r.X, ty + 35 * u, r.Width, 30 * u));
    }

    protected override void Draw(Graphics g, float u)
    {
        if (_clip.Count > 0 && !OursReady) _clip = new(); // something else was copied since
        Kit.Header(g, u, Width, _pickTitle ?? "Files", _engine, InBin || _path == null ? null : _path);
        DrawPlaces(g, u);
        float x = 640 * u, w = Width - x - 96 * u;
        var title = _search != null ? $"Results for {_search}" : InBin ? "Recycle Bin" : _path == null ? "Home" : System.IO.Path.GetFileName(_path.TrimEnd('\\')) is { Length: > 0 } n ? n : _path;
        var hf = Theme.H(46 * u); float tw = Math.Min(Theme.Width(g, title, hf) + 4 * u, w * 0.6f);
        Theme.Line(g, title, hf, Theme.L.Text, new RectangleF(x, 176 * u, tw, 58 * u));
        string note = _busy ?? (_picked.Count > 0 ? $"{_picked.Count} selected" : _path == null && _search == null ? "" : _search != null && !InBin && _entries.Count >= MostHits ? $"The first {MostHits} found. Search for more of the name to see the rest" : $"{_entries.Count} item{(_entries.Count == 1 ? "" : "s")}");
        if (_busy == null && _clip.Count > 0) note += (note.Length > 0 ? ", " : "") + $"{_clip.Count} {(_clipCut ? "cut" : "copied")} and ready to paste";
        Theme.Line(g, note, Theme.T(27 * u), Theme.L.Mist, new RectangleF(x + tw + 24 * u, 182 * u, w - tw - 24 * u, 52 * u));

        float gap = (_cols == 3 ? 28 : 20) * u, cw = (w - gap * (_cols - 1)) / _cols;
        if (_entries.Count > 0)
            Kit.Grid(g, u, _grid, M, "file", new RectangleF(x, 256 * u, w, Height - 364 * u), _entries.Count, _sel, _cols, new SizeF(cw / u, _cols == 3 ? 294 : 222), new SizeF(gap / u, _cols == 3 ? 40 : 24), (i, r, f) => DrawEntry(g, r, u, f, _entries[i]), _hits);
        else
        {
            _hits.Clear();
            var area = new RectangleF(x, 256 * u, w, Height - 480 * u);
            if (_busy != null) Kit.Loading(g, u, area, _busy, M); else Kit.Empty(g, u, area, _search != null ? "Nothing found" : InBin ? "The Recycle Bin is empty" : _problem ?? "This folder is empty");
        }

        if (!_kb.IsOpen)
            Kit.Prompts(g, u, 96 * u, Height - 66 * u,
                ("A", _inSide ? "Open" : _entries.Count == 0 ? null : _pickDone != null && Cur is { IsDir: false } ? "Choose" : InBin ? "Restore or delete" : "Open"),
                ("X", _inSide || _path == null ? null : "Actions"), ("Y", _inSide || Cur is not { IsPlace: false } ? null : "Select"),
                ("Menu", "View"), ("View", "Search"), ("Dots", _path == null || _inSide ? null : "Up a folder"),
                ("B", _inSide ? "Close" : _picked.Count > 0 ? "Clear selection" : _search != null ? "End search" : _back.Count == 0 ? "Close" : "Back"));
        DrawMenu(g, u);
        float kb = M.To("kb", _kb.IsOpen ? 1 : 0, 240);
        if (kb > 0.01f && _kb.IsOpen)
        {
            using (var dim = new SolidBrush(Color.FromArgb((int)(150 * kb), Theme.L.Ink))) g.FillRectangle(dim, ClientRectangle);
            var st = g.Save(); g.TranslateTransform(0, (1 - kb) * 600 * u);
            _kb.Paint(g, ClientRectangle, u); g.Restore(st);
        }
    }

    List<MenuItem>? _lastMenu; string _lastTitle = ""; // still drawn while the panel slides away

    void DrawMenu(Graphics g, float u)
    {
        if (_menu != null) { if (_lastMenu == null) { _menuList.Reset(); } _lastMenu = _menu; _lastTitle = _menuTitle; }
        float v = M.To("panel", _menu != null ? 1 : 0, 220);
        if (v < 0.01f || _lastMenu == null) { _lastMenu = null; _menuHits.Clear(); return; }
        using (var dim = new SolidBrush(Color.FromArgb((int)(140 * v), Theme.L.Ink))) g.FillRectangle(dim, ClientRectangle);
        float x = Width - 590 * u * v;
        using (var b = new SolidBrush(Theme.L.Panel)) g.FillRectangle(b, x, 0, 590 * u + 2, Height);
        Theme.Line(g, _lastTitle, Theme.H(44 * u), Theme.L.Text, new RectangleF(x + 60 * u, 140 * u, 490 * u, 58 * u));
        var rows = _lastMenu.Select(m => new RowLook { Title = m.Title, Sub = m.Sub ?? "", Value = m.Value ?? "", On = m.On, Glyph = m.Glyph, Hue = m.Hue, Key = m.Title, Long = m.Info, Height = m.Info ? 122 : 0 }).ToList();
        Kit.List(g, u, _menuList, M, new RectangleF(x + 40 * u, 226 * u, 494 * u, Height - 350 * u), rows, _menuSel, _menuHits, 82, 16, !_lastMenu.All(m => m.Info));
        bool info = _lastMenu.All(m => m.Info);
        Kit.Prompts(g, u, x + 60 * u, Height - 66 * u, ("A", info ? null : "Pick"), ("B", "Close"));
    }

    /// <summary>For checking the look: a made-up folder, its actions and the Home places.</summary>
    public void Render(string folder)
    {
        _places = Places();
        if (_places.Count(p => !p.IsDrive) < 5) foreach (var (n, gl) in new[] { ("Desktop", "\uE8FC"), ("Downloads", "\uE896"), ("Documents", "\uE8A5"), ("Pictures", "\uE91B"), ("Captures", "\uE714") }) if (_places.All(p => p.Name != n)) _places.Insert(_places.Count(p => !p.IsDrive) - 1, new Entry { Name = n, Path = "C:\\" + n, IsDir = true, IsPlace = true, Glyph = gl });
        _entries = _places.Where(p => p.Path != "").ToList(); _sel = 1; Shot(System.IO.Path.Combine(folder, "files-home.png"));
        _path = "C:\\Downloads"; _back.Push(null);
        _entries = new[] { "Emulators", "Mods", "Screenshots of the week", "Setup.exe", "Manual.pdf", "Save backup.zip", "Notes.txt", "Recipe.docx", "Song.mp3", "Controller layout.json", "A very long file name that will not fit.txt", "Budget.xlsx" }
            .Select((n, i) => new Entry { Name = n, Path = "C:\\Downloads\\" + n, IsDir = i < 3, Sub = i < 3 ? "Yesterday" : $"Monday, {i * 7} MB" }).ToList();
        _picked.Add(_entries[4].Path); _sel = 3; Shot(System.IO.Path.Combine(folder, "files-folder.png"));
        ShowActions(); _menuSel = 1; Shot(System.IO.Path.Combine(folder, "files-actions.png"));
        ShowViewMenu(); _menuSel = 1; Shot(System.IO.Path.Combine(folder, "files-view.png"));
        _menu = null; AskText("Name the new folder", "New folder", _ => { }); Shot(System.IO.Path.Combine(folder, "files-name.png"));
        _kb.Close(); _picked.Clear(); _inSide = true; _side = 2; Shot(System.IO.Path.Combine(folder, "files-places.png"));
    }
}


/// <summary>The Recycle Bin through the Windows shell, so it can be browsed, restored and emptied in Files.</summary>
internal static class Bin
{
    static dynamic Folder() { var t = Type.GetTypeFromProgID("Shell.Application")!; dynamic sh = Activator.CreateInstance(t)!; return sh.NameSpace(10); }

    static T Sta<T>(Func<T> f)
    {
        T r = default!; Exception? err = null;
        var th = new Thread(() => { try { r = f(); } catch (Exception e) { err = e; } }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
        if (err != null) throw err;
        return r;
    }

    public static List<FilesScreen.BinEntry> List() => Sta(() =>
    {
        var list = new List<FilesScreen.BinEntry>();
        dynamic f = Folder();
        foreach (dynamic it in f.Items())
        {
            string name = it.Name, path = it.Path;
            long size = 0; try { size = (long)it.Size; } catch { }
            string from = ""; try { from = f.GetDetailsOf(it, 1); } catch { }
            string when = ""; try { when = f.GetDetailsOf(it, 2); } catch { }
            bool dir = false; try { dir = it.IsFolder; } catch { }
            DateTime deleted = default; try { if (it.ExtendedProperty("System.Recycle.DateDeleted") is DateTime d) deleted = d; } catch { }
            list.Add(new FilesScreen.BinEntry(name, path, size, from, when, dir, deleted));
        }
        return list;
    });

    /// <summary>Puts items back where they came from; returns how many are really out of the bin.</summary>
    public static int Restore(List<string> paths) => Sta(() =>
    {
        dynamic f = Folder();
        var want = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        var hits = new List<dynamic>();
        foreach (dynamic it in f.Items()) if (want.Contains((string)it.Path)) hits.Add(it);
        foreach (var it in hits)
        {
            bool done = false;
            foreach (dynamic v in it.Verbs())
            {
                string vn = ((string)v.Name).Replace("&", "");
                if (vn.StartsWith("Restore", StringComparison.OrdinalIgnoreCase) || vn.StartsWith("Undelete", StringComparison.OrdinalIgnoreCase)) { v.DoIt(); done = true; break; }
            }
            if (!done) it.InvokeVerb("undelete"); // the verb's own name, the same in every language
        }
        return paths.Count(p => !File.Exists(p) && !Directory.Exists(p));
    });

    /// <summary>Read-only files can't be deleted until they aren't.</summary>
    static void Unlock(string path)
    {
        void One(FileSystemInfo f) { if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly; }
        if (!Directory.Exists(path)) { One(new FileInfo(path)); return; }
        var d = new DirectoryInfo(path); One(d);
        if ((d.Attributes & FileAttributes.ReparsePoint) != 0) return; // a link: what it points to isn't being deleted
        foreach (var f in d.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })) One(f);
    }

    /// <summary>Permanently removes items that are already in the Recycle Bin (their files live under $Recycle.Bin).</summary>
    public static int Delete(List<string> paths)
    {
        int n = 0;
        foreach (var p in paths)
        {
            try
            {
                Unlock(p);
                if (Directory.Exists(p)) Directory.Delete(p, true); else File.Delete(p);
                // the matching $I info file
                var dir = System.IO.Path.GetDirectoryName(p); var nm = System.IO.Path.GetFileName(p);
                if (dir != null && nm.StartsWith("$R")) { var info = System.IO.Path.Combine(dir, "$I" + nm[2..]); if (File.Exists(info)) File.Delete(info); }
                n++;
            }
            catch { }
        }
        return n;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);
    public static void Empty() => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
}
