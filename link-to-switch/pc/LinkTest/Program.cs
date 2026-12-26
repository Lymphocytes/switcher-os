// A PC without screens, driven by lines on stdin. The phone's own tests talk to it.
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using LinkCore;

var dir = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("lts").FullName;
var devices = new Devices(dir);
var host = new LinkHost(devices, args.Length > 1 ? int.Parse(args[1]) : 0) { PcName = "Test PC ä" };
var lk = new object();
void Say(string s) { lock (lk) { Console.WriteLine(s); Console.Out.Flush(); } }
host.Log = s => { lock (lk) Console.Error.WriteLine(s); };
host.Welcome = () => new JsonObject { ["look"] = "Switcher" };
bool? numbersAnswer = null; string numbers = "";
host.ConfirmNumbers = async (name, n, ct) => { numbers = n; Say("NUMBERS " + n + " " + name); while (numbersAnswer == null) await Task.Delay(20, ct); return numbersAnswer.Value; };
PhoneSession? cur = null; int fast = 0; long fastSum = 0;
host.Connected += s => { cur = s; s.Message += m => Say("MSG " + m.ToJsonString()); s.FastPacket += p => { Interlocked.Increment(ref fast); Interlocked.Add(ref fastSum, p.Length); s.SendFast(p); }; s.Attach(); Say("CONNECTED " + s.Device.Name); };
host.Disconnected += s => Say("GONE " + s.Device.Name);
host.Paired += d => Say("PAIRED " + d.Name + "|" + d.Model);
host.Incoming = (s, h, w) =>
{
    using var sha = SHA256.Create(); long left = h.Num("size"), n = 0; using var ms = new MemoryStream();
    while (left > 0) { var (k, d) = w.Read(); if (k != Wire.Raw) throw new InvalidDataException(); ms.Write(d); left -= d.Length; n += d.Length; }
    w.Write(new JsonObject { ["t"] = "ok", ["sha"] = Convert.ToHexString(SHA256.HashData(ms.ToArray())) });
    Say("PUT " + h.Str("name") + " " + n);
};
var apk = Path.Combine(dir, "a.apk"); File.WriteAllBytes(apk, RandomNumberGenerator.GetBytes(3_000_001));
var web = new WebDoor(0, "<html>page</html>", apk, () => host.Pairing.Open);
Say($"READY {host.Port} {B64.To(devices.Identity.Fingerprint)} {web.Port} {dir}");
while (Console.ReadLine() is { } line)
{
    var p = line.Split(' ', 3);
    try
    {
        switch (p[0])
        {
            case "link": Say("LINK " + (host.Link() with { Addresses = new[] { "127.0.0.1" } }).Url("http://127.0.0.1:" + web.Port + "/")); break;
            case "unpair": host.Pairing.End(); Say("OK"); break;
            case "numbers": numbersAnswer = p[1] == "yes" ? true : p[1] == "no" ? false : null; host.Pairing.Begin(); Say("OK"); break;
            case "ask": Say("ANSWER " + (await cur!.Ask(p[1], p.Length > 2 ? (JsonObject)JsonNode.Parse(p[2])! : null, 5000)).ToJsonString()); break;
            case "get": { var b = await cur!.Get(p[1], p[2], 100, 8000); Say("GOT " + b.Length + " " + Convert.ToHexString(SHA256.HashData(b))); break; }
            case "manyget": { var all = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => cur!.Get("echo", i.ToString()))); Say("MANY " + (all.Select((b, i) => System.Text.Encoding.UTF8.GetString(b) == "echo" + i).All(x => x) ? "good" : "bad")); break; }
            case "file":
            {
                int size = int.Parse(p[1]); var b = RandomNumberGenerator.GetBytes(size);
                using var w = await cur!.Job("file", new JsonObject { ["name"] = p[2], ["size"] = size }, 8000);
                for (int o = 0; o < size; o += 65536) w.Write(Wire.Raw, b.AsSpan(o, Math.Min(65536, size - o)));
                w.Write(new JsonObject { ["t"] = "end" });
                var a = w.ReadJson(); Say("FILE " + (a.Str("sha") == Convert.ToHexString(SHA256.HashData(b)) ? "good" : "bad"));
                break;
            }
            case "send": cur!.Send((JsonObject)JsonNode.Parse(line[5..])!); Say("OK"); break;
            case "fast": Say($"FAST {fast} {fastSum}"); break;
            case "deafudp": host.Udp!.Dispose(); Say("OK"); break;
            case "forget": host.Forget(cur!.Device.Id); Say("OK"); break;
            case "count": Say("COUNT " + host.Sessions.Count + " " + devices.All.Count); break;
            case "quit": return;
        }
    }
    catch (Exception e) { Say("ERROR " + e.GetType().Name + " " + e.Message); }
}
