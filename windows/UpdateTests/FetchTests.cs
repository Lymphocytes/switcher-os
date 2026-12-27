using SwitcherOS.Updating;

static class FetchTests
{
    /// <summary>Gives some bytes and then nothing more, like a connection that went silent.</summary>
    sealed class Silent : MemoryStream
    {
        public Silent(byte[] b) : base(b) { }
        public override async ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken c = default)
        {
            int n = Read(b.Span); if (n > 0) return n;
            await Task.Delay(-1, c); return 0;
        }
    }
    sealed class Slow : MemoryStream
    {
        public Slow(byte[] b) : base(b) { }
        public override async ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken c = default) { await Task.Delay(60, c); return Read(b.Span[..1]); }
    }
    static async Task<Exception?> Error(Func<Task> t) { try { await t(); return null; } catch (Exception e) { return e; } }

    public static async Task Copy()
    {
        var b = new byte[200_000]; new Random(1).NextBytes(b); var to = new MemoryStream(); long last = 0;
        await Fetch.Copy(new MemoryStream(b), to, b.Length, TimeSpan.FromSeconds(5), n => last = n);
        Check.Is("a download arrives whole, with its progress", to.ToArray().SequenceEqual(b) && last == b.Length);
        Check.Is("one that is too large is stopped", await Error(() => Fetch.Copy(new MemoryStream(b), new MemoryStream(), 1000, TimeSpan.FromSeconds(5))) is InvalidDataException);
    }

    public static async Task Quiet()
    {
        var t = Error(() => Fetch.Copy(new Silent(new byte[10]), new MemoryStream(), 100, TimeSpan.FromMilliseconds(300)));
        Check.Is("a connection that goes silent ends the download", await Task.WhenAny(t, Task.Delay(5000)) == t && await t is TimeoutException);
        var to = new MemoryStream(); await Fetch.Copy(new Slow(new byte[10]), to, 10, TimeSpan.FromMilliseconds(400));
        Check.Is("a slow one that keeps coming goes on, however long it takes", to.Length == 10);
    }
}
