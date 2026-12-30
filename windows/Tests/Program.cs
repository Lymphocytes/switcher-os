using System.Text;
using SC2Switcher.Controller;
using SC2Switcher.UI;
using SC2Switcher.Shell;

int failed = 0;
void Is(string what, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) failed++; }

// restarting while the desktop is only back for a Store app
Is("next sign-in: straight to Home", NextSignInRule.SkipDesktop(true, true, true, null) && NextSignInRule.SkipDesktop(true, true, true, ""));
Is("next sign-in: the desktop, when game mode leaves it on or is off", !NextSignInRule.SkipDesktop(false, true, true, null) && !NextSignInRule.SkipDesktop(true, false, true, null) && !NextSignInRule.SkipDesktop(true, true, false, null));
Is("next sign-in: another program's setting stays", !NextSignInRule.SkipDesktop(true, true, true, "other.exe"));

// instant replay: lengths, words and which file is new
{
    Is("replay: longer and shorter, stopping at the ends", ReplayRule.Step(60, 1, true) == 120 && ReplayRule.Step(60, -1, true) == 30 && ReplayRule.Step(1200, 1, true) == 1200 && ReplayRule.Step(15, -1, true) == 15 && ReplayRule.Step(600, 1, false) == 600);
    Is("replay: a length set in AMD Software that isn't in the list", ReplayRule.Step(75, 1, true) == 120 && ReplayRule.Step(75, -1, true) == 60 && ReplayRule.Say(75) == "1 minute 15 seconds");
    Is("replay: how a length is said", ReplayRule.Last(60) == "last minute" && ReplayRule.Last(120) == "last 2 minutes" && ReplayRule.Last(30) == "last 30 seconds");
    var day = new DateTime(2026, 12, 28); var had = new HashSet<string> { "a.mp4" };
    Is("replay: the clip that's new", ReplayRule.New(had, new[] { ("a.mp4", day), ("b.mp4", day.AddHours(1)) }) == "b.mp4" && ReplayRule.New(had, new[] { ("a.mp4", day.AddHours(2)) }) == null);
    Is("replay: clips and pictures, nothing else", ReplayRule.IsFilm("x.MP4") && ReplayRule.IsCapture("x.png") && !ReplayRule.IsFilm("x.png") && !ReplayRule.IsCapture("x.tmp"));
    Is("recording: says if it started or stopped", ReplayRule.Recorded(false, true, "AMD Software", true) == "Recording started. Hold ••• to stop it" && ReplayRule.Recorded(false, true, "AMD Software", false).EndsWith("replay menu") && ReplayRule.Recorded(true, false, "AMD Software", true).StartsWith("Recording stopped"));
    Is("recording: doesn't claim what it can't tell", ReplayRule.Recorded(false, false, "AMD Software", true) == "Start or stop recording sent to AMD Software" && ReplayRule.Recorded(true, true, "AMD Software", true).StartsWith("Still recording"));
    Is("recording: one hold of ••• starts nothing, however long after the last", !ReplayRule.HoldRecords(false, 1_000, ReplayRule.NotAsked) && !ReplayRule.HoldRecords(false, 60_000, 1_000));
    Is("recording: a second hold right after starts it", ReplayRule.HoldRecords(false, 3_000, 1_000));
    Is("recording: one hold stops the one that runs", ReplayRule.HoldRecords(true, 1_000, ReplayRule.NotAsked));
    Is("recording: asks to stop too where it can't be told if one runs", ReplayRule.AskHold(true).EndsWith("to start recording") && ReplayRule.AskHold(false).EndsWith("start or stop recording"));
    Is("replay: where a clip is", ReplayRule.Clock(67.9) == "1:07" && ReplayRule.Clock(3661) == "1:01:01" && ReplayRule.Clock(double.NaN) == "0:00");
}

// hiding: only what's new is restarted
string[] pads = { "HID\\XBOX", "USB\\XBOX" }; string[] puck = { "HID\\PUCK2", "HID\\PUCK3" };
Is("plugging in the puck leaves the wired controllers alone", PadChoice.ToHide(pads.Concat(puck), pads, true).SequenceEqual(puck));
Is("plugging in a wired controller leaves the puck alone", PadChoice.ToHide(puck.Concat(pads), puck, true).SequenceEqual(pads));
Is("nothing new, nothing restarted", PadChoice.ToHide(pads, pads.Select(x => x.ToLower()), true).Count == 0);
Is("turning hiding on restarts everything once", PadChoice.ToHide(pads, pads, false).Count == 2);

// the music player: what comes next
{
    var songs = Enumerable.Range(0, 6).Select(n => "song" + n).ToList(); var r = new Random(1); var o = new SongOrder();
    var heard = new List<string> { o.First(songs, true, r)! }; for (int n = 0; n < 200; n++) heard.Add(o.Next(songs, true, r)!);
    Is("music: shuffle never plays a song again within three", Enumerable.Range(1, 200).All(n => heard[n] != heard[n - 1] && (n < 2 || heard[n] != heard[n - 2])) && heard.Distinct().Count() == 6);
    Is("music: Previous goes back through what was heard", o.Previous(songs, true) == heard[^2] && o.Previous(songs, true) == heard[^3]);
    Is("music: and Next comes forward the same way", o.Next(songs, true, r) == heard[^2] && o.Next(songs, true, r) == heard[^1]);
    o.Clear(); o.First(songs, false, r);
    Is("music: in order, round the end both ways", o.Previous(songs, false) == "song5" && o.Next(songs, false, r) == "song0" && o.Next(songs, false, r) == "song1");
    var two = new List<string> { "a", "b" }; o.Clear(); var t0 = o.First(two, true, r); Is("music: two songs take turns", o.Next(two, true, r) != t0 && o.Next(two, true, r) == t0);
    var one = new List<string> { "a" }; o.Clear(); o.First(one, true, r); Is("music: one song repeats, none is nothing", o.Next(one, true, r) == "a" && o.Previous(one, true) == "a" && o.Next(new List<string>(), true, r) == null);
}

// setup: the USB sticks as Windows PowerShell lists them (one drive comes without a list around it)
{
    const string one = "{\"Number\":2,\"FriendlyName\":\"Kingston DataTraveler \",\"Size\":62008590336}", two = "{\"Number\":3,\"FriendlyName\":\"SanDisk Ultra\",\"Size\":30752636928}";
    Is("install drive: one stick is found", SwitcherOSSetup.DriveMaker.ReadDrives(one) is [{ Number: 2, Name: "Kingston DataTraveler", Bytes: 62008590336 }]);
    Is("install drive: two sticks are found", SwitcherOSSetup.DriveMaker.ReadDrives($"[{one},{two}]") is [{ Number: 2 }, { Number: 3 }]);
    var ext = SwitcherOSSetup.DriveMaker.ReadDrives("{\"Number\":4,\"FriendlyName\":\"WD Elements\",\"Size\":2000398934016,\"On\":\"E: Backup, F:\",\"Media\":\"External hard disk media\"}")[0];
    Is("install drive: an external hard drive is called that", ext is { HardDrive: true, On: "E: Backup, F:" });
    Is("install drive: a Windows file on the drive itself is noticed", ext.Holds("f:\\win11.iso") && ext.Holds("E:\\a\\b.iso") && !ext.Holds("C:\\Users\\f\\win11.iso") && !ext.Holds(""));
    Is("install drive: today's Windows 11 doesn't fit on 8 GB, but does on 16 GB", SwitcherOSSetup.DriveMaker.Needs(7_900_000_000) > SwitcherOSSetup.DriveMaker.Holds(8_000_000_000) && SwitcherOSSetup.DriveMaker.Needs(7_900_000_000) < SwitcherOSSetup.DriveMaker.Holds(15_500_000_000));
    Is("install drive: no stick, no crash", SwitcherOSSetup.DriveMaker.ReadDrives("") is [] && SwitcherOSSetup.DriveMaker.ReadDrives("[]") is [] && SwitcherOSSetup.DriveMaker.ReadDrives("oops") is []);
}

// names typed in Files
{
    Is("names: ordinary ones are fine", new[] { "notes.txt", "Game v1.2", ".hidden", "Console", "a.b.c" }.All(n => FileNameRule.Problem(n) == null));
    Is("names: ones Windows refuses or changes are not", new[] { "..", ".", "notes.", "a/b", "what?", "CON", "nul.txt" }.All(n => FileNameRule.Problem(n) != null));
    Is("names: a type that was left out is put back", FileNameRule.KeepType("notes.txt", "ideas") == "ideas.txt" && FileNameRule.KeepType("notes.txt", "ideas.md") == "ideas.md" && FileNameRule.KeepType("README", "INFO") == "INFO" && FileNameRule.KeepType(".gitignore", "rules") == "rules");
    Is("names: another type is noticed", !FileNameRule.SameType("notes.txt", "v1.2") && FileNameRule.SameType("a.TXT", "b.txt"));
}

// who's in charge
Is("a resting controller doesn't let go of a held button", !PadChoice.TakesOver(idle: true, pressed: false, activeIdle: false, activeSilentMs: 1500));
Is("a resting controller doesn't take over from a resting one", !PadChoice.TakesOver(true, false, true, 5));
Is("a resting controller takes over once the other is off", PadChoice.TakesOver(true, false, true, 3500));
Is("a press takes over from a resting controller", PadChoice.TakesOver(false, true, true, 5));
Is("a press takes over even while the other is held", PadChoice.TakesOver(false, true, false, 5));
Is("two held controllers don't keep swapping", !PadChoice.TakesOver(false, false, false, 5));

// "Press A again to shut down"
Is("confirm: the first press asks", ConfirmRule.Press(false, 0, 10_000) == ConfirmRule.Next.Ask);
Is("confirm: a double press is not an answer", ConfirmRule.Press(true, 13_000, 10_060) == ConfirmRule.Next.Ignore && ConfirmRule.Press(true, 13_000, 10_349) == ConfirmRule.Next.Ignore);
Is("confirm: a second press is", ConfirmRule.Press(true, 13_000, 10_350) == ConfirmRule.Next.Go && ConfirmRule.Press(true, 13_000, 13_000) == ConfirmRule.Next.Go);
Is("confirm: too late asks again", ConfirmRule.Press(true, 13_000, 13_001) == ConfirmRule.Next.Ask);

// Restart, Shut down and Sign out: what's still open is asked about first
Is("leaving: nothing open, nothing to ask", !StillOpenRule.Asks(0) && StillOpenRule.Asks(1));
Is("leaving: folder windows have nothing to save", !StillOpenRule.Counts("explorer") && StillOpenRule.Counts("notepad"));
Is("leaving: one program", StillOpenRule.Text(new[] { "Notepad" }) == "Notepad is still open. Anything you haven't saved in it is lost.");
Is("leaving: two windows of one program count once", StillOpenRule.Text(new[] { "Notepad", "Notepad" }) == StillOpenRule.Text(new[] { "Notepad" }));
Is("leaving: more programs", StillOpenRule.Text(new[] { "Notepad", "Paint", "Notepad" }) == "2 programs are still open. Anything you haven't saved in them is lost.");
Is("leaving: the press that opened the question doesn't answer it", !StillOpenRule.Answers(1000, 1100) && StillOpenRule.Answers(1000, 1400));

// setup: the stick passes on this PC's time zone and keyboard
{
    var file = AppContext.BaseDirectory; while (!File.Exists(Path.Combine(file, "Setup", "first-start.xml"))) file = Path.GetDirectoryName(file)!;
    var xml = File.ReadAllText(Path.Combine(file, "Setup", "first-start.xml"));
    var to = SwitcherOSSetup.Region.Fill(xml, "W. Europe Standard Time", "0407:00000407", "de-DE");
    Is("stick: time zone, keyboard and date format are filled in", to.Contains("<TimeZone>W. Europe Standard Time</TimeZone>") && to.Contains("<InputLocale>0407:00000407</InputLocale>") && to.Contains("<UserLocale>de-DE</UserLocale>") && to.StartsWith("<?xml") && to.Contains("--first-run</CommandLine>"));
    Is("stick: what isn't known stays", SwitcherOSSetup.Region.Fill(xml, null, null, null).Contains("<InputLocale>en-US</InputLocale><SystemLocale>en-US</SystemLocale>") && !SwitcherOSSetup.Region.Fill(xml, null, null, null).Contains("TimeZone"));
    Is("stick: a plain keyboard", SwitcherOSSetup.Region.Keyboard("00000809", null) == "0809:00000809");
    Is("stick: a keyboard chosen besides the language's own (US Dvorak)", SwitcherOSSetup.Region.Keyboard("d0010409", "00010409") == "0409:00010409");
    Is("stick: Japanese goes by name", SwitcherOSSetup.Region.Keyboard("00000411", null) == "ja-JP");
    Is("stick: odd keyboards are left out", SwitcherOSSetup.Region.Keyboard("00001000", null) == null && SwitcherOSSetup.Region.Keyboard("a0000409", null) == null && SwitcherOSSetup.Region.Keyboard("nonsense", null) == null && SwitcherOSSetup.Region.Keyboard(null, null) == null);
    Is("stick: odd formats are left out", SwitcherOSSetup.Region.Format("en-GB") == "en-GB" && SwitcherOSSetup.Region.Format("uz-Latn-UZ") == null && SwitcherOSSetup.Region.Format("") == null);
}

// Battle.net's list: field numbers from its product.db
byte[] F(int no, params byte[][] parts) { var b = parts.SelectMany(x => x).ToArray(); return new[] { (byte)(no << 3 | 2) }.Concat(V((ulong)b.Length)).Concat(b).ToArray(); }
byte[] N(int no, ulong v) => new[] { (byte)(no << 3) }.Concat(V(v)).ToArray();
byte[] V(ulong v) { var l = new List<byte>(); do { l.Add((byte)(v & 127 | (v > 127 ? 128u : 0))); v >>= 7; } while (v > 0); return l.ToArray(); }
byte[] T(int no, string t) => F(no, Encoding.UTF8.GetBytes(t));
var db = F(1, T(1, "agent"), T(2, "agent")).Concat(F(1, T(1, "fenris"), T(2, "fenris"), F(3, T(1, "D:/Games/Diablo IV")), F(4, F(1, N(1, 1), N(2, 1), N(3, 0), T(7, "2.5.1")), F(4, new byte[] { 2 << 3 | 1, 0, 0, 0, 0, 0, 0, 0xE0, 0x3F }, N(4, 8_000_000_000), N(5, 3_000_000_000))))).ToArray();
var bz = LauncherFiles.Blizzard(db);
Is("Battle.net: the game is found and its own agent left out", bz.Count == 1 && bz[0].Uid == "fenris" && bz[0].Folder == "D:\\Games\\Diablo IV");
Is("Battle.net: download progress", bz[0] is { Playable: true, UpToDate: false, Version: "2.5.1", Total: 8_000_000_000, Left: 3_000_000_000 });
Is("Battle.net: a cut-off file doesn't crash", LauncherFiles.Blizzard(db[..^9]).Count <= 1 && LauncherFiles.Blizzard(new byte[] { 255, 255, 1 }).Count == 0);

var yaml = "\x01\x02version: 2.0\nroot:\n  name: Other\n  thumb_image: other.jpg\n  start_game:\n    register: HKEY_LOCAL_MACHINE\\SOFTWARE\\Ubisoft\\Launcher\\Installs\\11\\InstallDir\n\x05root:\n  name: l1\n  background_image: BACK\n  thumb_image: \"cover.jpg\"\n  start_game:\n    register: HKEY_LOCAL_MACHINE\\SOFTWARE\\Ubisoft\\Launcher\\Installs\\110\\InstallDir\nlocalizations:\n  default:\n    BACK: wide.jpg\n";
Is("Ubisoft: the right game's pictures", LauncherFiles.Ubisoft(yaml, "110") == ("cover.jpg", "wide.jpg") && LauncherFiles.Ubisoft(yaml, "11").Cover == "other.jpg" && LauncherFiles.Ubisoft(yaml, "5") == (null, null));
Is("EA: the real program, not the trial", LauncherFiles.EaPrograms("<launcher uid=\"1\"><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\EA\\X\\Install Dir]X_Trial.exe</filePath><trial>1</trial></launcher><launcher uid=\"2\"><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\EA\\X\\Install Dir]bin/X.exe</filePath><trial>0</trial></launcher>").SequenceEqual(new[] { "bin\\X.exe" }));

// Bluetooth devices with the same name
{
    (string Id, string Name, bool On)[] d = { ("Bluetooth#Bluetoothaa:bb-11:11", "Pad", false), ("Bluetooth#Bluetoothaa:bb-22:22", "Pad", true), ("Bluetooth#Bluetoothaa:bb-33:33", "Buds", false), ("BluetoothLE#BluetoothLEaa:bb-44:44", "Buds", true),
        ("BluetoothLE#BluetoothLEaa:bb-66:66", "Xbox", true), ("BluetoothLE#BluetoothLEaa:bb-55:55", "Xbox", true) };
    var s = SameNameRule.Sort(d, x => x.Id, x => x.Name, x => x.On);
    Is("bluetooth: two of the same controller are two", s.Count(x => x.Dev.Name == "Pad") == 2 && s.Count(x => x.Dev.Name == "Xbox") == 2);
    Is("bluetooth: numbered the same way every time", s.Single(x => x.Name == "Xbox (2)").Dev.Id.EndsWith("66:66") && s.Single(x => x.Name == "Pad").Dev.Id.EndsWith("11:11"));
    Is("bluetooth: one headset seen two ways is one, the connected way", s.Single(x => x.Dev.Name == "Buds").Dev.On);
}

// game notifications
var seen = new Dictionary<string, LauncherFiles.Seen>();
string? Say(string k, string v, bool ready, bool waiting = false, bool first = false) => LauncherFiles.News(seen, k, k, v, null, ready, waiting, first);
Is("news: games already there are not news", Say("a", "1", true, first: true) == null && Say("a", "1", true) == null);
Is("news: a new game is ready to play", Say("b", "", false) == null && Say("b", "1", true) == "Ready to play" && Say("b", "1", true) == null);
Is("news: an update is told once", Say("a", "1", false, true) == "Needs an update before you can play" && Say("a", "1", false, true) == null && Say("a", "2", true) == "Updated to the newest version" && Say("a", "2", true) == null);
Is("news: checking files is not news", Say("a", "2", false) == null && Say("a", "2", true) == null);

// a PC whose sign-in skips the desktop, though game mode shouldn't turn it off
Is("desktop: back when Windows parts stay on", DesktopRule.BringBack(true, true, false, true));
Is("desktop: back when only the desktop stays on", DesktopRule.BringBack(true, true, true, false));
Is("desktop: stays away when game mode turns it off", !DesktopRule.BringBack(true, true, true, true));
Is("desktop: left alone when Windows starts it itself", !DesktopRule.BringBack(true, false, false, true));
Is("desktop: leaving game mode has its own way", !DesktopRule.BringBack(false, true, false, true));

// Windows parts in game mode: whatever happens, exactly what was there comes back
{
    var dir = Path.Combine(Path.GetTempPath(), "parts-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
    var jf = Path.Combine(dir, "j.json");
    var os = new FakeOs { Journal = jf }; os.State["search"] = "running"; os.State["maps"] = "stopped"; os.State["shell"] = "explorer.exe"; os.State["tips"] = "dword:1";
    Part P(string id, string off) => new(id, "fake", off, id, "", "");
    var all = new[] { P("search", "stopped"), P("maps", "stopped"), P("shell", "stub.exe"), P("tips", "dword:0"), P("gone", "stopped") };
    var j = new SC2Switcher.Shell.PartsJournal(jf, os);
    j.TurnOff(all);
    {
        var eaten = HomeShortcut.Eaten(0, TritonButtons.Steam | TritonButtons.Y, TritonButtons.Y);
        Is("home: the Y of Home + Y is held back", eaten == TritonButtons.Y);
        eaten = HomeShortcut.Eaten(eaten, TritonButtons.Y, 0);
        Is("home: still held back after Home is let go first", eaten == TritonButtons.Y);
        eaten = HomeShortcut.Eaten(eaten, TritonButtons.A, 0);
        Is("home: free again once Y is let go, and other buttons pass", eaten == 0);
    }
    Is("list: past the end goes to the top", ListStep.Step(4, 1, 5) == 0 && ListStep.Step(0, -1, 5) == 4 && ListStep.Step(2, 1, 5) == 3);
    ListStep.Repeating = true;
    Is("list: a held direction stops at the end", ListStep.Step(4, 1, 5) == 4 && ListStep.Step(0, -1, 5) == 0 && ListStep.AtEnd);
    ListStep.Repeating = false;
    Is("list: headers are skipped, also going round", ListStep.Step(3, 1, 4, i => i != 0) == 1 && ListStep.Step(1, -1, 4, i => i != 0) == 3 && ListStep.Step(1, 1, 4, i => i == 1) == 1);
    Is("list: an empty list stays put", ListStep.Step(0, 1, 0) == 0);
    Is("parts: turned off what was on", os.State["search"] == "stopped" && os.State["shell"] == "stub.exe" && os.State["tips"] == "dword:0");
    Is("parts: what was already off isn't noted", !j.IsOff("maps") && !j.IsOff("gone") && j.Entries.Count == 3);
    Is("parts: the note is on disk before the change", os.NotedBefore);
    os.State["search"] = "running"; j.TurnOff(all);                                    // Windows restarted the service by itself
    Is("parts: something that came back is turned off again, first note kept", os.State["search"] == "stopped" && j.Entries.Single(e => e.Part.Id == "search").Was == "running");
    var j2 = new SC2Switcher.Shell.PartsJournal(jf, os);                              // crash: a new run reads the notes
    Is("parts: a new run after a crash knows what was turned off", j2.Pending && j2.Entries.Count == 3);
    j2.PutBack(p => p.Id == "shell");
    Is("parts: one part can come back alone (Windows desktop for a moment)", os.State["shell"] == "explorer.exe" && os.State["search"] == "stopped" && j2.Entries.Count == 2);
    j2.PutBack();
    Is("parts: everything back exactly as it was", os.State["search"] == "running" && os.State["maps"] == "stopped" && os.State["tips"] == "dword:1" && !j2.Pending && !File.Exists(jf));
    j2.PutBack(); j2.TurnOff(Array.Empty<Part>());
    Is("parts: putting back twice changes nothing", os.Backs == 3);
    os.State["search"] = "running"; os.FailBack = true; j2.TurnOff(all); for (int i = 0; i < 3; i++) j2.PutBack();
    Is("parts: a part that won't come back is tried again later", j2.Pending);
    j2.PutBack(); Is("parts: and given up on after four tries", !j2.Pending);
    os.FailBack = false; os.State["search"] = "running"; os.State["shell"] = "explorer.exe"; os.State["tips"] = "dword:1";
    j2.TurnOff(all); File.WriteAllText(jf, "{ half a fi");                             // power cut while writing
    var j3 = new SC2Switcher.Shell.PartsJournal(jf, os); j3.PutBack();
    Is("parts: a half-written note falls back to the last good copy", os.State["search"] == "running" && os.State["shell"] == "explorer.exe");
    os.State["search"] = "running"; os.State["shell"] = "explorer.exe"; os.State["tips"] = "dword:1";
    var jLost = new SC2Switcher.Shell.PartsJournal(jf, os); jLost.TurnOff(all); File.Delete(jf);          // something took the journal away, its copy is left
    var jFound = new SC2Switcher.Shell.PartsJournal(jf, os);
    Is("parts: a lost note is written again from its copy", jFound.Pending && File.Exists(jf));
    jFound.PutBack();
    Is("parts: and nothing is left behind once all is back", !File.Exists(jf) && !File.Exists(jf + ".bak"));
    os.State["search"] = "running"; os.State["shell"] = "explorer.exe"; os.State["tips"] = "dword:1"; j3.TurnOff(all); int asked = 0, before = os.Backs;
    j3.PutBack(null, () => true);
    Is("parts: Windows is closing: nothing comes back, everything stays noted", os.Backs == before && os.State["shell"] == "stub.exe" && j3.IsOff("shell") && j3.Entries.All(e => e.Tries == 0) && File.Exists(jf));
    j3.PutBack(null, () => ++asked > 1);
    Is("parts: Windows starts closing halfway: the start-up program is left alone", os.Backs == before + 1 && os.State["shell"] == "stub.exe" && j3.IsOff("shell"));
    var j5 = new SC2Switcher.Shell.PartsJournal(jf, os); j5.TurnOff(all); j5.PutBack();
    Is("parts: after that restart, leaving game mode still brings everything back", os.State["search"] == "running" && os.State["shell"] == "explorer.exe" && !j5.Pending);
    os.Journal = null; os.State["search"] = "running"; os.FailOff = true; var j4 = new SC2Switcher.Shell.PartsJournal(Path.Combine(dir, "k.json"), os); j4.TurnOff(new[] { P("search", "stopped") });
    Is("parts: nothing noted when turning off didn't change anything", !j4.Pending);
    Directory.Delete(dir, true);
}

// start-up apps: how an entry is read
{
    bool There(string f) => f is @"C:\Program Files\My App\app.exe" or @"C:\Tools\t.exe";
    Is("start-up: quotation marks", StartupCommand.Split("\"C:\\Program Files\\My App\\app.exe\" /min \"a b\"", There) == (@"C:\Program Files\My App\app.exe", "/min \"a b\""));
    Is("start-up: spaces and no quotation marks", StartupCommand.Split(@"C:\Program Files\My App\app.exe /min", There) == (@"C:\Program Files\My App\app.exe", "/min") && StartupCommand.Split(@"C:\Program Files\My App\app.exe", There) == (@"C:\Program Files\My App\app.exe", ""));
    Is("start-up: without .exe", StartupCommand.Split(@"C:\Tools\t -x", There) == (@"C:\Tools\t.exe", "-x"));
    Is("start-up: a program Windows finds itself", StartupCommand.Split("rundll32.exe some.dll,Go", There) == ("rundll32.exe", "some.dll,Go") && StartupCommand.Split("  notepad  ", There) == ("notepad", ""));
    Is("start-up: nothing", StartupCommand.Split("  ", There) == ("", "") && StartupCommand.Split("\"open", There) == ("open", ""));
}

// the helper: a crash brings Windows back, a restart doesn't
Is("helper: nothing while the switcher runs", !GoneRule.PutBack(true, false, false, 999_999));
Is("helper: a crash brings Windows back after a short wait", !GoneRule.PutBack(false, false, false, 1000) && GoneRule.PutBack(false, false, false, 1500));
Is("helper: Windows closing is never a crash, however long it takes", !GoneRule.PutBack(false, true, false, 600_000) && !GoneRule.PutBack(false, true, true, 600_000));
Is("helper: closed by Windows before its flag is up", !GoneRule.PutBack(false, false, true, 30_000));

// uninstalling
{
    bool There(string p) => p is @"C:\Program Files\Old Game\unins.exe" or @"C:\Tools\x.exe";
    Is("uninstall: a path without quotes", UninstallRule.Split(@"C:\Program Files\Old Game\unins.exe /S /log", There) == (@"C:\Program Files\Old Game\unins.exe", "/S /log"));
    Is("uninstall: a path in quotes", UninstallRule.Split("\"C:\\Program Files\\Old Game\\unins.exe\" -a \"b c\"", There) == (@"C:\Program Files\Old Game\unins.exe", "-a \"b c\""));
    Is("uninstall: nothing after it", UninstallRule.Split(@"C:\Tools\x.exe", There) == (@"C:\Tools\x.exe", ""));
    Is("uninstall: Windows' own tools and missing files are left to Windows", UninstallRule.Split("rundll32.exe dfshim.dll,Remove", There) == null && UninstallRule.Split(@"C:\Gone\un.exe /x", There) == null);
    Is("uninstall: a missing file is named", UninstallRule.Named(@"C:\Gone Game\un.exe /x") == @"C:\Gone Game\un.exe" && UninstallRule.Named("rundll32.exe a,b") == null);
    Is("uninstall: only an answer counts", UninstallRule.Said("OK\r\n", "OK") && !UninstallRule.Said("At line:1\r\n+ Rename-Computer 'x'; 'OK'\r\n", "OK"));
}

Is("helper: a cancelled shutdown that closed the switcher brings Windows back in the end", GoneRule.PutBack(false, false, true, 60_000));
Is("helper: a cancelled shutdown that closed the switcher starts it again", GoneRule.StartAgain(false, true, 1500, 9000) && GoneRule.StartAgain(false, true, -1, 60_000));
Is("helper: Windows is still closing, or was a moment ago", !GoneRule.StartAgain(true, true, 0, 600_000) && !GoneRule.StartAgain(false, true, 500, 600_000) && !GoneRule.StartAgain(false, true, -1, 30_000));
Is("helper: Windows gives up on closing by itself after a minute: started again, not put back", !GoneRule.PutBack(false, false, true, 62_000, 250) && !GoneRule.PutBack(false, false, true, 62_000, 1600) && GoneRule.StartAgain(false, true, 1600, 62_000));
Is("helper: a crash or a normal exit doesn't start it again", !GoneRule.StartAgain(false, false, -1, 600_000));
Is("helper: a crash in game mode starts it again", GoneRule.AfterCrash(true, true, false, -1) && GoneRule.AfterCrash(true, true, false, 600_000));
Is("helper: what counts as a crash", GoneRule.IsCrash(0xE0434352) && GoneRule.IsCrash(0xC0000005));
Is("helper: closed by you, from Task Manager or by Setup is no crash", !GoneRule.IsCrash(0) && !GoneRule.IsCrash(1) && !GoneRule.IsCrash(uint.MaxValue) && !GoneRule.IsCrash(259));
Is("helper: no crash, so it stays closed", !GoneRule.AfterCrash(false, true, false, -1));
Is("helper: a crash with game mode off leaves you where you are", !GoneRule.AfterCrash(true, false, false, -1));
Is("helper: not while Setup is replacing the files", !GoneRule.AfterCrash(true, true, true, -1));
Is("helper: it crashes again soon: the Windows desktop stays", !GoneRule.AfterCrash(true, true, false, 60_000));
Is("helper: quicker than the starter's own restart of the switcher", GoneRule.GraceMs + 1000 < 4000);

// Explorer windows that Files can't stand in for
Is("Control Panel pages are opened by their whole path", ExplorerPageRule.WithFolder("ncpa.cpl", "/sys", f => true) == Path.Combine("/sys", "ncpa.cpl") && ExplorerPageRule.WithFolder("joy.CPL", "/sys", f => true) == Path.Combine("/sys", "joy.CPL"));
Is("anything else is opened as asked", ExplorerPageRule.WithFolder("ncpa.cpl", "/sys", f => false) == "ncpa.cpl" && ExplorerPageRule.WithFolder("explorer.exe", "/sys", f => true) == "explorer.exe" && ExplorerPageRule.WithFolder("ms-settings:sound", "/sys", f => true) == "ms-settings:sound" && ExplorerPageRule.WithFolder("/other/x.cpl", "/sys", f => true) == "/other/x.cpl");
Is("explorer: Network connections is left open", ExplorerPageRule.ControlPanel("::{26EE0668-A00A-44D7-9371-BEB064C98683}\\3\\::{7007ACC7-3202-11D1-AAD2-00805FC1270E}") && ExplorerPageRule.ControlPanel("::{7007acc7-3202-11d1-aad2-00805fc1270e}"));
Is("hidden desktop: its windows, also the one you never see", HiddenDesktopRule.IsDesktop("Progman") && HiddenDesktopRule.IsDesktop("ApplicationManager_DesktopShellWindow"));
Is("hidden desktop: other windows are left alone", !HiddenDesktopRule.IsDesktop("Notepad") && !HiddenDesktopRule.IsDesktop("CabinetWClass") && !HiddenDesktopRule.IsDesktop(""));
Is("hidden desktop: only once it lasts, and not while an app is starting", HiddenDesktopRule.GoBack(3, 60_000) && !HiddenDesktopRule.GoBack(2, 60_000) && !HiddenDesktopRule.GoBack(5, 4000));
Is("explorer: Control Panel is left open", ExplorerPageRule.ControlPanel("::{26EE0668-A00A-44D7-9371-BEB064C98683}\\0") && ExplorerPageRule.ControlPanel("::{21EC2020-3AEA-1069-A2DD-08002B30309D}"));
Is("explorer: folders, This PC and the Recycle Bin go to Files", !ExplorerPageRule.ControlPanel("C:\\Users") && !ExplorerPageRule.ControlPanel("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}") && !ExplorerPageRule.ControlPanel("::{645FF040-5081-101B-9F08-00AA002F954E}") && !ExplorerPageRule.ControlPanel(null));

// the performance overlay's numbers
{
    var f = new SC2Switcher.Shell.Perf.FrameTimes(); Is("frames: nothing yet", f.Fps(0) == 0 && f.Low(0) == 0 && f.Graph(10).Length == 0);
    double t = 100; for (int i = 0; i < 600; i++) f.Add(t += 1 / 60.0);
    Is("frames: a steady 60", Math.Abs(f.Fps(t) - 60) < 0.01 && Math.Abs(f.Low(t) - 60) < 0.01);
    Is("frames: handed over late, still 60", Math.Abs(f.Fps(t + 1.5) - 60) < 0.01); Is("frames: a picture that stands still", f.Fps(t + 4) == 0);
    for (int i = 0; i < 20; i++) f.Add(t += 0.05); Is("frames: stutters show in the slowest frames", Math.Abs(f.Low(t) - 20) < 0.01 && f.Graph(5).All(x => Math.Abs(x - 50) < 0.01));
    double was = f.Last; f.Add(was - 0.01); Is("frames: late events are dropped", f.Last == was);
    var h = new SC2Switcher.Shell.Perf.FrameTimes(); double s = 0; for (int i = 0; i < 5000; i++) h.Add(s += 1 / 240.0); Is("frames: 240 a second for a while", Math.Abs(h.Fps(s) - 240) < 0.1 && h.Graph(180).Length == 180);
    var v = new SC2Switcher.Shell.Perf.FrameTimes(); v.Add(1); v.Add(3); Is("frames: slower than one a second", Math.Abs(v.Fps(3) - 0.5) < 0.01);
}

// Steam's settings file: only the asked values change
{
    const string v = "\"UserLocalConfigStore\"\n{\n\t\"friends\"\n\t{\n\t\t\"name\"\t\t\"a \\\"quoted\\\" { name\"\n\t\t\"system\"\n\t\t{\n\t\t\t\"Corner\"\t\t\"9\"\n\t\t}\n\t}\n\t\"system\"\n\t{\n\t\t\"Corner\"\t\t\"1\"\n\t\t\"in\"\n\t\t{\n\t\t\t\"Level\"\t\t\"8\"\n\t\t}\n\t}\n}\n";
    string G(string s, string k) => SC2Switcher.Shell.Perf.VdfEdit.Get(s, "system", k) ?? "none";
    Is("steam file: reads the right section", G(v, "Corner") == "1" && G(v, "Level") == "none");
    var a = SC2Switcher.Shell.Perf.VdfEdit.Set(v, "system", ("Corner", "3"));
    Is("steam file: one value changes, nothing else", a == v.Replace("\"Corner\"\t\t\"1\"", "\"Corner\"\t\t\"3\""));
    var b = SC2Switcher.Shell.Perf.VdfEdit.Set(v, "system", ("Level", "2"));
    Is("steam file: a missing value is added", G(b, "Level") == "2" && G(b, "Corner") == "1" && b.Replace("\n\t\t\"Level\"\t\t\"2\"", "") == v);
    var c = SC2Switcher.Shell.Perf.VdfEdit.Set("\"U\"\r\n{\r\n}\r\n", "system", ("Corner", "0"), ("Level", "4"));
    Is("steam file: a missing section is added", G(c, "Corner") == "0" && G(c, "Level") == "4" && !c.Replace("\r\n", "").Contains('\n'));
    bool no = false; try { SC2Switcher.Shell.Perf.VdfEdit.Set(v[..^4], "system", ("Corner", "3")); } catch (FormatException) { no = true; } Is("steam file: half a file is refused", no);
}

// Locked: the menu and Home don't listen
Is("desktop in front: Settings or Home was open, so it gets the keyboard back at once", DesktopFrontRule.WaitMs(true, 600_000) == 0 && DesktopFrontRule.WaitMs(true, 3000) == 0);
Is("desktop in front: an app was closed", DesktopFrontRule.WaitMs(false, 600_000) == 1500);
Is("desktop in front: an app is still starting", DesktopFrontRule.WaitMs(false, 3000) == 7200);
Is("locked: a locked PC", AwayRule.Away((AwayRule.Active, AwayRule.Locked)));
Is("locked: another user is on the screen", AwayRule.Away((AwayRule.Disconnected, AwayRule.Unlocked)));
Is("locked: signed in and in use", !AwayRule.Away((AwayRule.Active, AwayRule.Unlocked)));
Is("locked: Windows doesn't say, so the controller keeps working", !AwayRule.Away(null) && !AwayRule.Away((AwayRule.Active, -1)));

// the browser: which page may send which message
{
    bool Ok(string? from, string? m) => SwitcherBrowser.PageMessages.Allowed(from, m);
    const string own = "https://browser.switcher/downloads", site = "https://example.com/";
    string[] commands = { "address", "tab:0", "closetab:0", "newtab", "unbookmark:0", "clearhistory", "openfile:0", "showfile:0", "canceldl:0", "toggleads", "search:Bing", "zoom:1.5", "music", "clearcookies" };
    Is("browser: its own pages can send every command", commands.All(c => Ok(own, c)));
    string?[] others = { site, "http://browser.switcher/downloads", "https://browser.switcher.example.com/", "https://browser.switcher@example.com/", "https://example.com/?https://browser.switcher/", "https://browser.switcher:8443/", "https://music.switcher/player.html", "data:text/html,x", "about:blank", "file:///C:/x.html", "", null };
    Is("browser: no other page can", others.All(o => commands.All(c => !Ok(o, c))));
    Is("browser: the D-pad works on every page", Ok(site, "snap:10,20") && Ok(own, "snap:10,20"));
    Is("browser: only the music player sends music messages", Ok("https://music.switcher/player.html", "music:{}") && !Ok(site, "music:{}") && !Ok(own, "music:{}"));
    Is("browser: an empty message is nothing", !Ok(own, null) && !Ok(own, ""));
}

// "Start with Windows": only the sign-in trigger of setup's task changes
{
    const string ns = "xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"";
    string Made(string triggers, string settings = "<Settings><Priority>7</Priority></Settings>") => $"<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.3\" {ns}><RegistrationInfo /><Triggers>{triggers}</Triggers><Principals><Principal id=\"Author\"><UserId>PC\\Zo\u00eb</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>{settings}<Actions><Exec><Command>C:\\SwitcherOS\\SC2Switcher\\SC2Switcher.exe</Command><Arguments>--tray</Arguments></Exec></Actions></Task>";
    var on = Made("<LogonTrigger><Enabled>true</Enabled><UserId>PC\\Zo\u00eb</UserId></LogonTrigger>");
    var off = SignInTask.With(on, false);
    Is("sign-in task: on and off are read", SignInTask.IsOn(on) && !SignInTask.IsOn(off) && SignInTask.IsOn(Made("<LogonTrigger />")));
    Is("sign-in task: a disabled task or one without a sign-in trigger is off", !SignInTask.IsOn(Made("<LogonTrigger />", "<Settings><Enabled>false</Enabled></Settings>")) && !SignInTask.IsOn(Made("")));
    Is("sign-in task: off keeps the task, its program and its account", off.Contains("SC2Switcher.exe") && off.Contains("Zo\u00eb") && off.Contains("HighestAvailable") && !off.Contains("<Settings><Enabled>false"));
    Is("sign-in task: off and on again is the same task", System.Xml.Linq.XNode.DeepEquals(System.Xml.Linq.XDocument.Parse(SignInTask.With(off, true)).Root, System.Xml.Linq.XDocument.Parse(on).Root));
    Is("sign-in task: a missing trigger is made for the task's account", SignInTask.IsOn(SignInTask.With(Made(""), true)) && SignInTask.With(Made(""), true).IndexOf("Zo\u00eb") < SignInTask.With(Made(""), true).IndexOf("<Principals>"));
    Is("sign-in task: another program's task isn't ours", SignInTask.Runs(on, @"c:\switcheros\sc2switcher\sc2switcher.exe") && !SignInTask.Runs(on, @"D:\SC2Switcher.exe"));
}
Is("enter: a held key repeats, also with the slowest repeat Windows has", HeldKeyRule.Held(true, 33) && HeldKeyRule.Held(true, 2000));
Is("enter: let go on the lock screen, where the switcher can't see it, so the next one is a new press", !HeldKeyRule.Held(true, 5000));
Is("enter: let go and pressed again", !HeldKeyRule.Held(false, 100));

Console.WriteLine(failed == 0 ? "all passed" : failed + " failed");
return failed;

sealed class FakeOs : IPartsOs
{
    public Dictionary<string, string> State = new(); public bool NotedBefore = true, FailBack, FailOff; public int Backs;
    public string? Read(Part p) => State.TryGetValue(p.Id, out var v) && v != p.Target ? v : null;
    public string? Journal;
    public bool Off(Part p, string was) { if (Journal != null && !(File.Exists(Journal) && File.ReadAllText(Journal).Contains("\"" + p.Id + "\""))) NotedBefore = false; if (FailOff) return false; State[p.Id] = p.Target; return true; }
    public bool Back(Part p, string was) { if (FailBack) return false; Backs++; State[p.Id] = was; return true; }
}
