using System.Runtime.InteropServices;

namespace SC2Switcher.Native;

/// <summary>Plays a video file in a window, with Windows' own player (MFPlay): the clips that recorders make, without another program.</summary>
internal sealed class FilmPlayer : IDisposable
{
    IPlayer? _p; readonly Listener _l;
    bool _playing, _ended, _seeking; double? _want;

    /// <summary>Raised on the thread that made the player.</summary>
    public event Action<int>? Failed;
    /// <summary>What Windows says when there is nothing to play the sound on: it then doesn't play the picture either.</summary>
    public const int NoSound = unchecked((int)0xC00D4E84);
    public event Action? Ended;
    public double Seconds { get; private set; }
    public bool Playing => _playing;

    public FilmPlayer(string path, IntPtr window)
    {
        _l = new Listener(this);
        int hr = MFPCreateMediaPlayer(path, true, 0, _l, window, out _p);
        if (hr < 0 || _p == null) { _p = null; throw new InvalidOperationException($"no player (0x{hr:X8})"); }
        _playing = true;
    }

    /// <summary>Where it is, in seconds.</summary>
    public double At { get { if (_want is { } w) return w; if (_ended) return Seconds; var v = new PropVariant(); return _p != null && _p.GetPosition(ref Time, ref v) >= 0 ? v.Value / 1e7 : 0; } }

    public void PlayOrPause() { if (_playing) Pause(); else { _ended = false; _playing = _p?.Play() >= 0; } }
    public void Pause() { if (!_playing) return; _p?.Pause(); _playing = false; }

    public void Skip(double seconds)
    {
        if (_p == null || Seconds <= 0) return;
        double to = Math.Clamp(At + seconds, 0, Math.Max(0, Seconds - 0.2));
        if (_ended) { _ended = false; Go(to); _playing = _p.Play() >= 0; } else Go(to);
    }

    /// <summary>One jump at a time: while one is under way only the latest place is remembered.</summary>
    void Go(double to)
    {
        _want = to; if (_seeking || _p == null) return;
        var v = new PropVariant { Type = 20 /*VT_I8*/, Value = (long)(to * 1e7) };
        _sent = to; _seeking = _p.SetPosition(ref Time, ref v) >= 0;
        if (!_seeking) _want = null;
    }
    double _sent;

    public void Resized() => _p?.UpdateVideo();

    void On(int type, int hr)
    {
        if (_p == null) return;
        if (hr < 0 || type == 10 /*error*/) { Failed?.Invoke(hr); return; }
        switch (type)
        {
            case 3: _seeking = false; if (_want is { } w && w != _sent) Go(w); else _want = null; break;
            case 6: { var v = new PropVariant(); if (_p.GetDuration(ref Time, ref v) >= 0) Seconds = v.Value / 1e7; break; }
            case 11: _playing = false; _ended = true; Ended?.Invoke(); break;
        }
    }

    public void Dispose()
    {
        var p = _p; _p = null; _playing = false;
        if (p == null) return;
        try { p.Shutdown(); } catch { }
        Marshal.FinalReleaseComObject(p); // lets go of the file
    }

    sealed class Listener : IListener { readonly FilmPlayer _o; public Listener(FilmPlayer o) => _o = o; public void OnMediaPlayerEvent(IntPtr e) { try { _o.On(Marshal.ReadInt32(e), Marshal.ReadInt32(e, 4)); } catch (Exception x) { Program.Trace("film: " + x.Message); } } }

    static Guid Time; // all zeros: positions in 100 nanoseconds
    [StructLayout(LayoutKind.Explicit, Size = 24)] struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public long Value; }

    [DllImport("mfplay.dll", CharSet = CharSet.Unicode)]
    static extern int MFPCreateMediaPlayer(string url, [MarshalAs(UnmanagedType.Bool)] bool start, uint options, IListener listener, IntPtr window, out IPlayer? player);

    [ComImport, Guid("766C8FFB-5FDB-4fea-A28D-B912996F51BD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IListener { [PreserveSig] void OnMediaPlayerEvent(IntPtr header); }

    // The order is the interface: the ones that aren't used stand here to keep the others in their place.
    [ComImport, Guid("A714590A-58AF-430a-85BF-44F5EC838D85"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPlayer
    {
        [PreserveSig] int Play();
        [PreserveSig] int Pause();
        [PreserveSig] int Stop();
        [PreserveSig] int FrameStep();
        [PreserveSig] int SetPosition(ref Guid type, ref PropVariant at);
        [PreserveSig] int GetPosition(ref Guid type, ref PropVariant at);
        [PreserveSig] int GetDuration(ref Guid type, ref PropVariant length);
        void SetRate(); void GetRate(); void GetSupportedRates(); void GetState();
        void CreateMediaItemFromURL(); void CreateMediaItemFromObject(); void SetMediaItem(); void ClearMediaItem(); void GetMediaItem();
        void GetVolume(); void SetVolume(); void GetBalance(); void SetBalance(); void GetMute(); void SetMute();
        void GetNativeVideoSize(); void GetIdealVideoSize(); void SetVideoSourceRect(); void GetVideoSourceRect(); void SetAspectRatioMode(); void GetAspectRatioMode(); void GetVideoWindow();
        [PreserveSig] int UpdateVideo();
        void SetBorderColor(); void GetBorderColor(); void InsertEffect(); void RemoveEffect(); void RemoveAllEffects();
        [PreserveSig] int Shutdown();
    }
}
