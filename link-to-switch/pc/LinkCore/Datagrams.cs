using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace LinkCore;

/// <summary>
/// The quick lane for touch, controller and sound: small encrypted packets that may get lost and are never sent again.
/// Packet: 0x4C, session (4), counter (8), content + 16 bytes proof. Each direction has its own key, handed out over TLS.
/// </summary>
public sealed class FastLane
{
    public readonly uint Session;
    public readonly byte[] UpKey, DownKey;   // phone to PC, PC to phone
    readonly AesGcm _open, _seal;
    readonly object _lo = new(), _ls = new();
    ulong _seen; ulong _window; ulong _next;
    /// <summary>Where the phone's packets come from. Follows the phone when its address changes, but only for packets it proved.</summary>
    public volatile EndPoint? Peer;
    public long LastAt;
    public Action<byte[]>? Got;

    public FastLane()
    {
        Session = BinaryPrimitives.ReadUInt32LittleEndian(RandomNumberGenerator.GetBytes(4));
        UpKey = RandomNumberGenerator.GetBytes(32); DownKey = RandomNumberGenerator.GetBytes(32);
        _open = new AesGcm(UpKey, 16); _seal = new AesGcm(DownKey, 16);
    }

    public byte[] Seal(ReadOnlySpan<byte> plain)
    {
        var p = new byte[13 + plain.Length + 16];
        lock (_ls)
        {
            Head(p, Session, ++_next);
            Span<byte> nonce = stackalloc byte[12]; p.AsSpan(5, 8).CopyTo(nonce[4..]);
            _seal.Encrypt(nonce, plain, p.AsSpan(13, plain.Length), p.AsSpan(13 + plain.Length), p.AsSpan(0, 13));
        }
        return p;
    }

    static void Head(byte[] p, uint s, ulong n) { p[0] = 0x4C; BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(1), s); BinaryPrimitives.WriteUInt64BigEndian(p.AsSpan(5), n); }

    /// <summary>The content, or null when the packet isn't genuine or was seen before.</summary>
    public byte[]? Open(ReadOnlySpan<byte> p)
    {
        if (p.Length < 29) return null;
        ulong n = BinaryPrimitives.ReadUInt64BigEndian(p[5..]);
        var plain = new byte[p.Length - 29];
        lock (_lo)
        {
            if (n == 0 || n + 63 < _seen || n <= _seen && (_window >> (int)(_seen - n) & 1) != 0) return null;
            Span<byte> nonce = stackalloc byte[12]; p.Slice(5, 8).CopyTo(nonce[4..]);
            try { _open.Decrypt(nonce, p[13..^16], p[^16..], plain, p[..13]); } catch (CryptographicException) { return null; }
            if (n > _seen) { ulong d = n - _seen; _window = d >= 64 ? 1 : _window << (int)d | 1; _seen = n; }
            else _window |= 1ul << (int)(_seen - n);
        }
        return plain;
    }
}

/// <summary>The UDP port: finds which phone a packet belongs to, and answers phones that are looking for this PC.</summary>
public sealed class UdpDoor : IDisposable
{
    readonly Socket _s; readonly Thread _t; volatile bool _stop;
    readonly Dictionary<uint, FastLane> _lanes = new();
    readonly Func<string> _hello;
    static readonly byte[] Ask = "LTS?1"u8.ToArray();
    public int Port => ((IPEndPoint)_s.LocalEndPoint!).Port;

    /// <param name="hello">What to answer to "is there a PC here?": name, id and port, nothing private.</param>
    public UdpDoor(int port, Func<string> hello)
    {
        _hello = hello;
        _s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 20, SendBufferSize = 1 << 20 };
        if (OperatingSystem.IsWindows()) try { _s.IOControl(-1744830452, new byte[4], null); } catch { } // a phone that left must not break receiving
        _s.EnableBroadcast = true;
        _s.Bind(new IPEndPoint(Addresses.Listen, port));
        _t = new Thread(Loop) { IsBackground = true, Name = "link udp", Priority = ThreadPriority.AboveNormal };
        _t.Start();
    }

    public void Add(FastLane l) { lock (_lanes) _lanes[l.Session] = l; }
    public void Remove(FastLane l) { lock (_lanes) _lanes.Remove(l.Session); }

    void Loop()
    {
        var b = new byte[2048];
        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
        while (!_stop)
        {
            int n;
            try { n = _s.ReceiveFrom(b, ref from); } catch (SocketException) { if (_stop) return; Thread.Sleep(5); continue; } catch (ObjectDisposedException) { return; }
            try
            {
                if (n >= 5 && b.AsSpan(0, 5).SequenceEqual(Ask)) { _s.SendTo(System.Text.Encoding.UTF8.GetBytes("LTS!1" + _hello()), from); continue; }
                if (n < 29 || b[0] != 0x4C) continue;
                FastLane? l; lock (_lanes) _lanes.TryGetValue(BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(1)), out l);
                var plain = l?.Open(b.AsSpan(0, n));
                if (plain == null || plain.Length == 0) continue;
                if (!from.Equals(l!.Peer)) l.Peer = new IPEndPoint(((IPEndPoint)from).Address, ((IPEndPoint)from).Port);
                l.LastAt = Environment.TickCount64;
                if (plain[0] == Fast.Ping) { plain[0] = Fast.Pong; Send(l, plain); continue; }
                l.Got?.Invoke(plain);
            }
            catch (Exception e) when (e is not OutOfMemoryException) { }
        }
    }

    public bool Send(FastLane l, ReadOnlySpan<byte> plain)
    {
        if (l.Peer is not { } to) return false;
        try { _s.SendTo(l.Seal(plain), to); return true; } catch (SocketException) { return false; } catch (ObjectDisposedException) { return false; }
    }

    public void Dispose() { _stop = true; _s.Dispose(); }
}

/// <summary>First byte of a quick packet.</summary>
public static class Fast { public const byte Ping = 1, Pong = 2, Touch = 3, Pad = 4, Mic = 5, PcSound = 6, PhoneSound = 7; }
