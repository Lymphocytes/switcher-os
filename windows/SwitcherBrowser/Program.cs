using System.IO.Pipes;

namespace SwitcherBrowser;

internal static class Program
{
    public const string PipeName = "SwitcherBrowser.Open";

    [STAThread]
    static int Main(string[] args)
    {
        string? shot = null;
        var rest = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--shot" && i + 1 < args.Length) { shot = args[++i]; continue; }
            rest.Add(args[i]);
        }
        string? url = rest.FirstOrDefault(a => !a.StartsWith("--"));
        int at = rest.IndexOf("--adtest");
        if (at >= 0 && at + 1 < rest.Count) { AdEngine.SelfTest(rest[at + 1]); return 0; }
        if (rest.Contains("--import-test")) { Store.Prefs.ImportedBrave = false; Import.FromBraveOnce(); return 0; }

        int pics = rest.IndexOf("--render");
        if (pics >= 0 && pics + 1 < rest.Count) { ApplicationConfiguration.Initialize(); BrowserForm.Render(rest[pics + 1]); return 0; }

        using var mutex = new Mutex(true, shot == null ? "SwitcherBrowser.Main" : "SwitcherBrowser.Shot", out bool first);
        if (!first) { Send(url ?? ""); return 0; } // already open: it comes to the front (and opens the link)

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Store.Log(e.Exception);
        var form = new BrowserForm(url, shot);
        if (shot == null) Listen(form);
        Application.Run(form);
        return 0;
    }

    static void Send(string url)
    {
        try
        {
            using var p = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            p.Connect(5000);
            using var w = new StreamWriter(p);
            w.WriteLine(url);
        }
        catch { }
    }

    /// <summary>A second start of the browser hands its link to this one over a pipe.</summary>
    static void Listen(BrowserForm form)
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var p = new NamedPipeServerStream(PipeName, PipeDirection.In, 1);
                    p.WaitForConnection();
                    using var r = new StreamReader(p);
                    var line = r.ReadLine() ?? "";
                    for (int i = 0; i < 200 && !form.IsHandleCreated; i++) Thread.Sleep(50); // still starting
                    form.BeginInvoke(() => form.OpenFromOutside(line.Trim()));
                }
                catch { Thread.Sleep(500); }
            }
        }) { IsBackground = true, Name = "open pipe" };
        t.Start();
    }
}
