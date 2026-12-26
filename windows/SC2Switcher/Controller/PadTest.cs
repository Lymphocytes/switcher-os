namespace SC2Switcher.Controller;

/// <summary>
/// "SC2Switcher.exe --pad-test FILE [seconds]": opens every non-Steam controller (read only, nothing hidden, no virtual pads),
/// buzzes each once, and logs what it reads to FILE. For checking a controller on real hardware without the full app.
/// </summary>
internal static class PadTest
{
    public static int Run(string file, int seconds)
    {
        using var w = new StreamWriter(file, false) { AutoFlush = true };
        void Log(string s) { lock (w) w.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s); }
        var hid = Pads.OpenNew(_ => false);
        var xin = Enumerable.Range(0, 4).Where(i => XInputPad.Present((uint)i)).Select(i => new XInputPad(i)).ToList();
        var all = hid.Concat<IPad>(xin).ToList();
        Log($"found {all.Count}: " + string.Join("; ", all.Select(p => $"{p.Kind} [{p.Connection}] {p.Path}")));
        var last = new Dictionary<IPad, TritonState>();
        void On(IPad p, TritonState s)
        {
            lock (last)
            {
                last.TryGetValue(p, out var o);
                bool moved = Math.Abs(s.LeftX - o.LeftX) > 6000 || Math.Abs(s.LeftY - o.LeftY) > 6000 || Math.Abs(s.RightX - o.RightX) > 6000 ||
                             Math.Abs(s.RightY - o.RightY) > 6000 || Math.Abs(s.LeftTrigger - o.LeftTrigger) > 6000 || Math.Abs(s.RightTrigger - o.RightTrigger) > 6000 ||
                             (s.HasImu && (Math.Abs(s.GyroX - o.GyroX) > 3000 || Math.Abs(s.GyroZ - o.GyroZ) > 3000));
                if (s.Buttons == o.Buttons && !moved && last.ContainsKey(p)) return;
                last[p] = s;
            }
            Log($"{p.Kind} {p.Path.Split('#').ElementAtOrDefault(1) ?? p.Path}: [{s.Buttons}] L({s.LeftX},{s.LeftY}) R({s.RightX},{s.RightY}) LT {s.LeftTrigger} RT {s.RightTrigger}" +
                (s.HasImu ? $" gyro({s.GyroX},{s.GyroY},{s.GyroZ})" : "") +
                (s.Has(TritonButtons.RightPadTouch) ? $" pad({s.RightPadX},{s.RightPadY})" : "") + $" bat {p.Battery}");
        }
        foreach (var p in all) { p.StateReceived += On; p.Lost += x => Log("lost " + x.Kind); p.Start(); }
        Thread.Sleep(800);
        foreach (var p in all) { Log("buzz " + p.Kind); p.PlayStartupChimeAsync().Wait(2000); }
        long end = Environment.TickCount64 + seconds * 1000L;
        while (Environment.TickCount64 < end) { foreach (var p in xin) p.Poll(); Thread.Sleep(4); }
        foreach (var p in all) p.Dispose();
        Log("done");
        return 0;
    }
}
