using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace LinkToSwitch;

/// <summary>
/// Windows drops input from a normal program while one that runs as administrator is in front (Switcher OS's Home does).
/// With the person's permission, a second, tiny copy of this program runs as administrator and does one thing: press what this one tells it to.
/// The rest, which talks to the network and opens files, stays a normal program.
/// </summary>
internal static class Hands
{
    const int Size = 40; static readonly object L = new(); static NamedPipeServerStream? _pipe; static bool _asking;
    public static bool On { get { lock (L) return _pipe != null; } }
    public static bool Asking => _asking;
    public static string Trouble { get; private set; } = "";

    public static void TurnOn()
    {
        if (On || _asking) return; _asking = true; Trouble = "";
        Task.Run(() =>
        {
            NamedPipeServerStream? p = null;
            try
            {
                var name = "LinkToSwitch." + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
                p = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                using var c = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--hands {name} {Environment.ProcessId}") { UseShellExecute = true, Verb = "runas" })!;
                using var late = new CancellationTokenSource(15_000); p.WaitForConnectionAsync(late.Token).GetAwaiter().GetResult();
                if (!GetNamedPipeClientProcessId(p.SafePipeHandle, out uint who) || who != c.Id) throw new IOException("someone else answered");
                lock (L) { _pipe = p; p = null; }
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { Trouble = "Windows wasn't given the OK"; }
            catch (Exception e) { Trouble = "It couldn't start"; Program.Log("hands: " + e.GetType().Name); }
            finally { p?.Dispose(); _asking = false; Program.Ui(Hub.Touch); }
        });
    }
    public static void TurnOff() { lock (L) { _pipe?.Dispose(); _pipe = null; } }

    /// <summary>True when the helper took it.</summary>
    public static bool Press(ReadOnlySpan<byte> input)
    {
        lock (L)
        {
            if (_pipe == null) return false;
            try { _pipe.Write(input); return true; } catch (Exception e) { Program.Log("hands: " + e.GetType().Name); try { _pipe.Dispose(); } catch { } _pipe = null; }
        }
        Program.Ui(Hub.Touch); return false;
    }

    /// <summary>The helper itself. It ends as soon as the program that started it does.</summary>
    public static int Serve(string name, string parent)
    {
        try
        {
            using var p = new NamedPipeClientStream(".", name, PipeDirection.In); p.Connect(10_000);
            if (!GetNamedPipeServerProcessId(p.SafePipeHandle, out uint who) || who.ToString() != parent) return 2;
            using (var o = Process.GetProcessById((int)who)) if (!string.Equals(o.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return 2;
            var b = new byte[Size]; while (true) { p.ReadExactly(b); if (BitConverter.ToUInt32(b) <= 1) SendInput(1, b, Size); }
        }
        catch (EndOfStreamException) { return 0; }
        catch { return 1; }
    }

    static long _looked; static bool _guarded; static readonly int Mine = Level(GetCurrentProcess());
    /// <summary>Whether the program in front runs higher than this one, so Windows ignores our input.</summary>
    public static bool Blocked
    {
        get
        {
            if (On) return false; long now = Environment.TickCount64; if (now - _looked < 700) return _guarded; _looked = now;
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid); var h = pid == 0 ? IntPtr.Zero : OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return _guarded = false; try { return _guarded = Level(h) > Mine; } finally { CloseHandle(h); }
        }
    }
    static int Level(IntPtr process)
    {
        if (!OpenProcessToken(process, 8, out var t)) return 0; var b = Marshal.AllocHGlobal(256);
        try { return GetTokenInformation(t, 25, b, 256, out _) ? Marshal.ReadInt32(GetSidSubAuthority(Marshal.ReadIntPtr(b), 0)) : 0; } finally { Marshal.FreeHGlobal(b); CloseHandle(t); }
    }
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(SafeHandle p, out uint id);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(SafeHandle p, out uint id);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, byte[] i, int size);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr t);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr t, int kind, IntPtr b, int size, out int need);
    [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthority(IntPtr sid, uint i);
}
