using System.Text;

namespace SC2Switcher.Controller;

/// <summary>
/// What the switcher itself saw pressed while a report was being made, for every kind of controller it has open, the Steam
/// Controller included. Button names and how often, how far sticks and triggers went; nothing about when.
/// </summary>
internal sealed class PressLog : IDisposable
{
    const TritonButtons Touch = TritonButtons.LeftStickTouch | TritonButtons.RightStickTouch | TritonButtons.LeftGripTouch |
                                TritonButtons.RightGripTouch | TritonButtons.LeftPadTouch | TritonButtons.RightPadTouch;
    static readonly TritonButtons[] All = Enum.GetValues<TritonButtons>().Where(b => b != 0 && ((ulong)b & ((ulong)b - 1)) == 0 && (b & Touch) == 0).Distinct().ToArray();

    sealed class Seen
    {
        public string Name = "";
        public TritonButtons Before;
        public readonly SortedDictionary<TritonButtons, int> Count = new();
        public int LeftStick, RightStick, LeftTrigger, RightTrigger;
    }

    readonly Engine _engine;
    readonly Dictionary<string, Seen> _seen = new();

    public PressLog(Engine engine) { _engine = engine; engine.StateSeen += See; }
    public void Dispose() => _engine.StateSeen -= See;

    void See(IPad? pad, TritonState s)
    {
        var name = pad == null ? "simulated" : pad.Kind + " (" + pad.Connection + ")";
        lock (_seen)
        {
            if (!_seen.TryGetValue(name, out var x)) _seen[name] = x = new Seen { Name = name };
            var fresh = s.Buttons & ~x.Before;
            foreach (var b in All) if ((fresh & b) != 0) x.Count[b] = x.Count.GetValueOrDefault(b) + 1;
            x.Before = s.Buttons;
            x.LeftStick = Math.Max(x.LeftStick, Math.Max(Math.Abs((int)s.LeftX), Math.Abs((int)s.LeftY)));
            x.RightStick = Math.Max(x.RightStick, Math.Max(Math.Abs((int)s.RightX), Math.Abs((int)s.RightY)));
            x.LeftTrigger = Math.Max(x.LeftTrigger, (int)s.LeftTrigger);
            x.RightTrigger = Math.Max(x.RightTrigger, (int)s.RightTrigger);
        }
    }

    static int Percent(int v) => Math.Min(100, (int)Math.Round(v / 327.67));

    public override string ToString()
    {
        var sb = new StringBuilder("\nPressed while this report was made, as the switcher read it:\n");
        lock (_seen)
        {
            foreach (var x in _seen.Values)
                sb.Append("  ").Append(x.Name).Append(": ")
                  .Append(x.Count.Count == 0 ? "no buttons" : string.Join(", ", x.Count.Select(b => b.Key + (b.Value > 1 ? " x" + b.Value : ""))))
                  .Append($"; farthest: left stick {Percent(x.LeftStick)}%, right stick {Percent(x.RightStick)}%, left trigger {Percent(x.LeftTrigger)}%, right trigger {Percent(x.RightTrigger)}%\n");
            if (_seen.Count == 0) sb.Append("  no controller sent anything\n");
        }
        return sb.ToString();
    }
}
