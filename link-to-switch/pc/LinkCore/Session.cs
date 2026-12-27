using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;

namespace LinkCore;

/// <summary>One connected phone.</summary>
public sealed class PhoneSession : IDisposable
{
    public readonly Device Device;
    public readonly JsonObject Hello;
    public readonly FastLane Lane = new();
    public readonly IPAddress Address;
    readonly Wire _main; Wire? _data;
    readonly BlockingCollection<(byte, byte[])> _out = new(4000);
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonObject>> _asks = new();
    readonly ConcurrentDictionary<long, TaskCompletionSource<byte[]>> _gets = new();
    readonly ConcurrentDictionary<string, TaskCompletionSource<Wire>> _jobs = new();
    readonly TaskCompletionSource _gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long _n;
    int _ended;

    /// <summary>A message that isn't an answer. Raised on the connection's thread.</summary>
    public event Action<JsonObject>? Message;
    /// <summary>Quick packets, over UDP or, when a network blocks that, through the main connection.</summary>
    public event Action<byte[]>? FastPacket;
    internal readonly LinkHost Host;
    public bool Alive => _ended == 0;
    public Task Gone => _gone.Task;

    internal PhoneSession(LinkHost host, Device d, JsonObject hello, Wire main, IPAddress from)
    {
        Host = host; Device = d; Hello = hello; _main = main; Address = from;
        Lane.Got = p => FastPacket?.Invoke(p);
        new Thread(WriteLoop) { IsBackground = true, Name = "link out" }.Start();
    }

    void WriteLoop()
    {
        try
        {
            while (!_out.IsCompleted)
            {
                // Something at least every 10 seconds, so both sides notice when the other is gone.
                if (_out.TryTake(out var m, 10000)) _main.Write(m.Item1, m.Item2);
                else if (!_out.IsCompleted) _main.Write(new JsonObject { ["t"] = "beat" });
            }
        }
        catch { Dispose(); }
    }

    readonly ManualResetEventSlim _listening = new(false);
    /// <summary>Call once <see cref="Message"/> has its listener: messages wait until then, so none is lost.</summary>
    public void Attach() => _listening.Set();

    internal void ReadLoop()
    {
        try
        {
            _listening.Wait(5000);
            while (true)
            {
                var (k, d) = _main.Read();
                if (k == Wire.Raw) { if (d.Length > 0) { if (d[0] == Fast.Ping) { d[0] = Fast.Pong; Queue(Wire.Raw, d); } else FastPacket?.Invoke(d); } continue; }
                var m = Wire.Parse(d);
                switch (m.Str("t"))
                {
                    case "beat": break;
                    case "answer": if (_asks.TryRemove(m.Num("n"), out var a)) a.TrySetResult(m); break;
                    case "none": if (_gets.TryRemove(m.Num("n"), out var g)) g.TrySetResult(Array.Empty<byte>()); break;
                    case "nojob": if (_jobs.TryRemove(m.Str("job"), out var j)) j.TrySetException(new IOException(m.Str("why", "The phone said no"))); break;
                    default: try { Message?.Invoke(m); } catch (Exception e) { Host.Log("message " + m.Str("t") + ": " + e); } break;
                }
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException or Org.BouncyCastle.Tls.TlsException) { Host.Log("phone left: " + e.Message); }
        finally { Dispose(); }
    }

    /// <summary>The second connection, for pictures. Belongs to the thread that calls this.</summary>
    internal void DataLoop(Wire w)
    {
        var old = Interlocked.Exchange(ref _data, w); old?.Dispose();
        try
        {
            while (true)
            {
                var (k, d) = w.Read();
                if (k != Wire.Raw || d.Length < 8) continue;
                if (_gets.TryRemove(BinaryPrimitives.ReadInt64BigEndian(d), out var g)) g.TrySetResult(d.AsSpan(8).ToArray());
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException or Org.BouncyCastle.Tls.TlsException) { }
        finally { w.Dispose(); }
    }

    void Queue(byte kind, byte[] d) { try { if (!_out.TryAdd((kind, d))) Dispose(); } catch (InvalidOperationException) { } } // a phone that stopped listening is let go

    public void Send(JsonObject m) => Queue(Wire.Json, System.Text.Encoding.UTF8.GetBytes(m.ToJsonString()));
    public void Send(string t, params (string, JsonNode?)[] more) { var m = new JsonObject { ["t"] = t }; foreach (var (k, v) in more) m[k] = v; Send(m); }

    /// <summary>A question to the phone. Throws TimeoutException when it doesn't answer.</summary>
    public async Task<JsonObject> Ask(string what, JsonObject? args = null, int ms = 15000)
    {
        long n = Interlocked.Increment(ref _n);
        var tcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        _asks[n] = tcs;
        var m = args ?? new JsonObject(); m["t"] = "ask"; m["n"] = n; m["what"] = what;
        Send(m);
        try { return await Wait(tcs.Task, ms); } finally { _asks.TryRemove(n, out _); }
    }

    /// <summary>A picture from the phone; empty when it has none.</summary>
    public async Task<byte[]> Get(string what, string key, int size = 0, int ms = 20000)
    {
        long n = Interlocked.Increment(ref _n);
        var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _gets[n] = tcs;
        Send("get", ("n", n), ("what", what), ("key", key), ("size", size));
        try { return await Wait(tcs.Task, ms); } finally { _gets.TryRemove(n, out _); }
    }

    async Task<T> Wait<T>(Task<T> t, int ms)
    {
        var first = await Task.WhenAny(t, _gone.Task, Task.Delay(ms));
        if (first == t) return await t;
        throw first == _gone.Task ? new IOException("The phone disconnected") : new TimeoutException("The phone didn't answer");
    }

    /// <summary>Asks the phone to open another connection for one job (a file, the screen) and waits for it.</summary>
    public async Task<Wire> Job(string t, JsonObject args, int ms = 60000)
    {
        var id = Guid.NewGuid().ToString("N");
        var tcs = new TaskCompletionSource<Wire>(TaskCreationOptions.RunContinuationsAsynchronously);
        _jobs[id] = tcs; if (t == "screen") _still[id] = true;
        args["t"] = t; args["job"] = id;
        Send(args);
        try { var w = await Wait(tcs.Task, ms); if (t == "screen") _ = _gone.Task.ContinueWith(_ => w.Dispose()); return w; }
        catch { if (!_jobs.TryRemove(id, out _) && tcs.Task.IsCompletedSuccessfully) tcs.Task.Result.Dispose(); throw; }
        finally { _still.TryRemove(id, out _); }
    }
    /// <summary>The phone's screen sends nothing while its picture doesn't change, so silence there isn't a fault. The main connection notices when the phone is gone.</summary>
    readonly ConcurrentDictionary<string, bool> _still = new();
    internal bool CanBeStill(string id) => _still.ContainsKey(id);
    internal bool TakeJob(string id, Wire w) => _jobs.TryRemove(id, out var t) && t.TrySetResult(w);

    /// <summary>Quick packet to the phone: UDP when that works, otherwise the main connection.</summary>
    public void SendFast(byte[] plain)
    {
        if (Environment.TickCount64 - Lane.LastAt < 4000 && Host.Udp!.Send(Lane, plain)) return;
        if (_out.Count < 50) Queue(Wire.Raw, plain);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0) return;
        _out.CompleteAdding();
        _main.Dispose(); _data?.Dispose();
        _listening.Set(); _gone.TrySetResult();
        Host.Ended(this);
    }
}
