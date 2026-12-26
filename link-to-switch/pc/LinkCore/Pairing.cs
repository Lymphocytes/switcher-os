using System.Security.Cryptography;
using System.Text;

namespace LinkCore;

/// <summary>What the QR code carries. The same code opens the download page and, in the app, pairs the phone.</summary>
public sealed record PairLink(string[] Addresses, int Port, byte[] Fingerprint, byte[] Secret, string Name)
{
    /// <summary>The part after the # of the web address. Browsers never send that part to the web server.</summary>
    public string Fragment() => $"v=1&a={string.Join(',', Addresses)}&p={Port}&f={B64.To(Fingerprint)}&s={B64.To(Secret)}&n={Uri.EscapeDataString(Name)}";
    public string Url(string page) => page + "#" + Fragment();
}

public static class B64
{
    public static string To(ReadOnlySpan<byte> d) => Convert.ToBase64String(d).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] From(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        try { return Convert.FromBase64String(s.PadRight((s.Length + 3) / 4 * 4, '=')); } catch (FormatException) { return Array.Empty<byte>(); }
    }
}

/// <summary>
/// Letting a new phone in, while the pairing page is open and never otherwise.
/// With the QR code: the code holds a one-time secret. Without a camera: both sides show the same six numbers, worked out from
/// the certificate the phone really sees, and the person checks that they match. Someone in between would show other numbers.
/// </summary>
public sealed class Pairing
{
    readonly object _l = new();
    byte[]? _secret; long _until;

    public static readonly TimeSpan OpenFor = TimeSpan.FromMinutes(10);

    public bool Open { get { lock (_l) return _secret != null && Environment.TickCount64 < _until; } }

    /// <summary>Starts (or keeps) accepting a new phone and returns the secret for the QR code.</summary>
    public byte[] Begin()
    {
        lock (_l)
        {
            if (_secret == null || Environment.TickCount64 >= _until) _secret = RandomNumberGenerator.GetBytes(16);
            _until = Environment.TickCount64 + (long)OpenFor.TotalMilliseconds;
            return _secret;
        }
    }
    public void End() { lock (_l) _secret = null; }

    /// <summary>True once for the right secret; it can't be used again.</summary>
    public bool Use(byte[] secret)
    {
        lock (_l)
        {
            if (_secret == null || Environment.TickCount64 >= _until || !CryptographicOperations.FixedTimeEquals(_secret, secret)) return false;
            _secret = null;
            return true;
        }
    }

    public static string Numbers(byte[] fingerprint, byte[] phoneNonce, byte[] pcNonce)
    {
        var h = SHA256.HashData(Encoding.ASCII.GetBytes("LTS1").Concat(fingerprint).Concat(phoneNonce).Concat(pcNonce).ToArray());
        uint n = (uint)(h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3]);
        return (n % 1_000_000).ToString("000000");
    }
}
