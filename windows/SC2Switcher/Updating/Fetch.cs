namespace SwitcherOS.Updating;

/// <summary>Reading a download that may go silent. HttpClient's own time limit ends when the file starts to arrive.</summary>
public static class Fetch
{
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(60);

    /// <summary>Copies a download of a known size. Stops when nothing arrives for a while, and when more arrives than there should be.</summary>
    public static async Task Copy(Stream from, Stream to, long size, TimeSpan silence, Action<long>? soFar = null)
    {
        var buf = new byte[1 << 16]; long done = 0;
        using var stop = new CancellationTokenSource();
        while (true)
        {
            int got;
            stop.CancelAfter(silence);
            try { got = await from.ReadAsync(buf, stop.Token).ConfigureAwait(false); }
            catch (Exception) when (stop.IsCancellationRequested) { throw new TimeoutException("The download stopped arriving."); }
            stop.CancelAfter(Timeout.InfiniteTimeSpan);   // writing may take its time
            if (got == 0) return;
            if ((done += got) > size) throw new InvalidDataException("The download is larger than it should be.");
            await to.WriteAsync(buf.AsMemory(0, got)).ConfigureAwait(false);
            soFar?.Invoke(done);
        }
    }
}
