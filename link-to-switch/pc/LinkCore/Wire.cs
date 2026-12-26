using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;

namespace LinkCore;

/// <summary>
/// One encrypted connection cut into frames: length (4 bytes, big end first), kind (1 byte), content.
/// Kind 0 is a JSON message, kind 1 is raw data. Reading belongs to one thread; any thread may write.
/// </summary>
public sealed class Wire : IDisposable
{
    public const int MaxFrame = 8 * 1024 * 1024;
    public const byte Json = 0, Raw = 1;

    readonly Stream _s;
    readonly Action _close;
    readonly object _w = new();
    readonly byte[] _head = new byte[5];
    int _closed;

    public Wire(Stream s, Action close) { _s = s; _close = close; }
    public bool Closed => _closed != 0;

    public (byte Kind, byte[] Data) Read(int max = MaxFrame)
    {
        _s.ReadExactly(_head);
        uint n = BinaryPrimitives.ReadUInt32BigEndian(_head);
        if (n > max) throw new InvalidDataException("frame of " + n + " bytes");
        var d = new byte[n];
        _s.ReadExactly(d);
        return (_head[4], d);
    }

    public JsonObject ReadJson(int max = MaxFrame)
    {
        var (k, d) = Read(max);
        if (k != Json) throw new InvalidDataException("expected a message");
        return Parse(d);
    }

    public static JsonObject Parse(ReadOnlySpan<byte> d)
    {
        try { return JsonNode.Parse(d) as JsonObject ?? throw new InvalidDataException("not an object"); }
        catch (System.Text.Json.JsonException e) { throw new InvalidDataException("bad message: " + e.Message); }
    }

    public void Write(byte kind, ReadOnlySpan<byte> data)
    {
        var b = System.Buffers.ArrayPool<byte>.Shared.Rent(data.Length + 5);
        try
        {
            BinaryPrimitives.WriteUInt32BigEndian(b, (uint)data.Length);
            b[4] = kind;
            data.CopyTo(b.AsSpan(5));
            lock (_w) { _s.Write(b, 0, data.Length + 5); _s.Flush(); }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(b); }
    }

    public void Write(JsonObject m) => Write(Json, Encoding.UTF8.GetBytes(m.ToJsonString()));

    public void Dispose() { if (Interlocked.Exchange(ref _closed, 1) == 0) try { _close(); } catch { } }
}

/// <summary>Reading messages without exceptions: a missing or odd value gives the fallback.</summary>
public static class JsonExt
{
    public static string Str(this JsonObject o, string k, string or = "") => o[k] is JsonValue v && v.TryGetValue(out string? s) ? s ?? or : or;
    public static long Num(this JsonObject o, string k, long or = 0) => o[k] is JsonValue v ? v.TryGetValue(out long l) ? l : v.TryGetValue(out double d) && double.IsFinite(d) ? (long)d : or : or;
    public static double Dbl(this JsonObject o, string k, double or = 0) => o[k] is JsonValue v ? v.TryGetValue(out double d) ? d : v.TryGetValue(out long l) ? l : or : or;
    public static bool Flag(this JsonObject o, string k, bool or = false) => o[k] is JsonValue v && v.TryGetValue(out bool b) ? b : or;
    public static JsonObject? Obj(this JsonObject o, string k) => o[k] as JsonObject;
    public static IEnumerable<JsonObject> List(this JsonObject o, string k) => (o[k] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>();
    public static IEnumerable<string> Strings(this JsonObject o, string k) => (o[k] as JsonArray)?.OfType<JsonValue>().Select(v => v.TryGetValue(out string? s) ? s : null).OfType<string>() ?? Enumerable.Empty<string>();
}
