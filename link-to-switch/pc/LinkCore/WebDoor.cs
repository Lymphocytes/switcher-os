using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LinkCore;

/// <summary>
/// A tiny web server that hands out the phone app and its download page on the home network, only while the pairing page is open.
/// It serves two things and nothing else, so there are no paths to escape from.
/// </summary>
public sealed class WebDoor : IDisposable
{
    readonly TcpListener _l; volatile bool _stop;
    readonly Func<bool> _open; readonly byte[] _page; readonly string _apk;
    int _busy;
    public int Port { get; }
    /// <summary>The phone started (false) or finished (true) downloading the app.</summary>
    public event Action<bool>? Download;

    public WebDoor(int port, string page, string apk, Func<bool> open)
    {
        _open = open; _page = Encoding.UTF8.GetBytes(page); _apk = apk;
        _l = new TcpListener(Addresses.Listen, port); _l.Start(16);
        Port = ((IPEndPoint)_l.LocalEndpoint).Port;
        new Thread(() =>
        {
            while (!_stop)
            {
                TcpClient c; try { c = _l.AcceptTcpClient(); } catch { if (_stop) return; Thread.Sleep(50); continue; }
                if (!_open()) { c.Dispose(); continue; }
                if (Interlocked.Increment(ref _busy) > 12) { Interlocked.Decrement(ref _busy); c.Dispose(); continue; }
                new Thread(() => { try { using (c) Serve(c); } catch { } finally { Interlocked.Decrement(ref _busy); } }) { IsBackground = true }.Start();
            }
        }) { IsBackground = true, Name = "link web" }.Start();
    }

    void Serve(TcpClient c)
    {
        c.ReceiveTimeout = 8000; c.SendTimeout = 30000;
        var s = c.GetStream();
        var sb = new StringBuilder(); int b;
        while (sb.Length < 8192 && (b = s.ReadByte()) >= 0) { sb.Append((char)b); if (sb.Length > 3 && sb[^1] == '\n' && sb[^2] == '\r' && sb[^3] == '\n') break; }
        var lines = sb.ToString().Split("\r\n"); var r = lines[0].Split(' ');
        if (r.Length < 2) return;
        bool head = r[0] == "HEAD";
        if (!head && r[0] != "GET") { Head(s, "405 Method Not Allowed", "text/plain", 0); return; }
        var path = r[1].Split('?')[0];
        if (path is "/" or "/link.html") { Head(s, "200 OK", "text/html; charset=utf-8", _page.Length); if (!head) s.Write(_page); }
        else if (path == "/LinkToSwitch.apk" && File.Exists(_apk))
        {
            using var f = File.OpenRead(_apk);
            long from = 0, len = f.Length;
            var range = lines.FirstOrDefault(l => l.StartsWith("Range: bytes=", StringComparison.OrdinalIgnoreCase))?[13..].Split('-');
            bool part = range is { Length: 2 } && range[1].Length == 0 && long.TryParse(range[0], out from) && from > 0 && from < len;
            if (!part) from = 0;
            Head(s, part ? "206 Partial Content" : "200 OK", "application/vnd.android.package-archive", len - from,
                "Accept-Ranges: bytes\r\nContent-Disposition: attachment; filename=\"LinkToSwitch.apk\"\r\n" + (part ? $"Content-Range: bytes {from}-{len - 1}/{len}\r\n" : ""));
            if (head) return;
            Download?.Invoke(false);
            f.Position = from; f.CopyTo(s, 128 * 1024);
            Download?.Invoke(true);
        }
        else Head(s, "404 Not Found", "text/plain", 0);
        s.Flush();
        try { c.Client.Shutdown(SocketShutdown.Send); c.ReceiveTimeout = 1000; while (s.ReadByte() >= 0) { } } catch { }
    }

    static void Head(Stream s, string status, string type, long len, string more = "") =>
        s.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {len}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n{more}\r\n"));

    public void Dispose() { _stop = true; _l.Stop(); }
}
