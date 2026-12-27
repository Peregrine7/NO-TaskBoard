using System;
using System.Globalization;

namespace TaskBoard;

// What one Task Board tells another about the task its player has set. Nobody sees this text:
//   TB1 SET CAP -37500 26500 EnRoute     TB1 JOIN 7656119... Active     TB1 ESCORT 7656119... -     TB1 CLEAR
// An aircraft flown by the AI is followed by the number the game gives it, which is far below any Steam ID.
// And about a ping, with the number of the unit it follows, if any. Some servers are told the same:
//   TB1 PING Enemy -37500 26500 1234     TB1 PING Ping -37500 26500 -     TB1 PING - for none any more
internal readonly struct TaskMessage
{
    private const string Version = "TB1", NoPhase = "-", NoUnit = "-";
    internal const string Clear = Version + " CLEAR", NoPing = Version + " PING -";
    internal const int MaxLength = 128;
    private const float MapLimit = 1000000f;

    internal readonly FlightTask Task;      // none for a clear or a join; a joined task is the leader's
    internal readonly float X, Z;
    internal readonly ulong Leader;         // Steam ID, or the aircraft's number for the AI; 0 unless following somebody
    internal readonly FlightPhase? Phase;
    internal readonly PingType? Ping;       // not about a task at all
    internal readonly uint Unit;            // 0 for a ping of a place

    private TaskMessage(PingType ping, float x, float z, uint unit) : this(FlightTask.None, x, z, 0, null)
    {
        Ping = ping;
        Unit = unit;
    }

    private TaskMessage(FlightTask task, float x, float z, ulong leader, FlightPhase? phase)
    {
        Task = task;
        X = x;
        Z = z;
        Leader = leader;
        Phase = phase;
    }

    internal uint? LeaderAircraft => Leader is > 0 and <= uint.MaxValue ? (uint)Leader : null;

    internal bool Ends => Task == FlightTask.None && Leader == 0 && Ping == null;

    // To the nearest 10 m, so that the same place always makes the same message.
    internal static string Set(FlightTask task, float x, float z, FlightPhase? phase) =>
        $"{Version} SET {task} {Metres(x)} {Metres(z)} {phase?.ToString() ?? NoPhase}";

    internal static string Follow(bool escort, ulong leader, FlightPhase? phase) =>
        $"{Version} {(escort ? "ESCORT" : "JOIN")} {leader.ToString(CultureInfo.InvariantCulture)} {phase?.ToString() ?? NoPhase}";

    internal static string SetPing(PingType type, float x, float z, uint unit) =>
        $"{Version} PING {type} {Metres(x)} {Metres(z)} {(unit == 0 ? NoUnit : unit.ToString(CultureInfo.InvariantCulture))}";

    internal static string Metres(float value) => ((int)Math.Round(value / 10f) * 10).ToString(CultureInfo.InvariantCulture);

    // Comes from another computer, so anything that is not exactly right is refused.
    internal static bool TryParse(string text, out TaskMessage message)
    {
        message = default;
        if (string.IsNullOrEmpty(text) || text.Length > MaxLength) return false;
        if (text == Clear) return true;
        string[] parts = text.Split(' ');
        if (parts.Length == 6 && parts[0] == Version && parts[1] == "PING") return TryPing(parts, out message);
        if (parts[0] != Version || !TryPhase(parts[parts.Length - 1], out FlightPhase? phase)) return false;
        if (parts.Length == 6 && parts[1] == "SET")
        {
            FlightTask task = Array.Find(FlightRules.Settable, t => t.ToString() == parts[2]);
            if (task == FlightTask.None || !TryMetres(parts[3], out float x) || !TryMetres(parts[4], out float z)) return false;
            message = new TaskMessage(task, x, z, 0, phase);
            return true;
        }
        if (parts.Length != 4 || parts[1] is not ("JOIN" or "ESCORT")
            || !ulong.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out ulong leader) || leader == 0) return false;
        message = new TaskMessage(parts[1] == "ESCORT" ? FlightTask.Escort : FlightTask.None, 0f, 0f, leader, phase);
        return true;
    }

    private static bool TryPing(string[] parts, out TaskMessage message)
    {
        message = default;
        uint unit = 0;
        if (!TryMetres(parts[3], out float x) || !TryMetres(parts[4], out float z)
            || parts[5] != NoUnit && (!uint.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out unit) || unit == 0)) return false;
        // A kind that a later version may add is still worth a look: none found is a plain ping.
        message = new TaskMessage(Array.Find(PingRules.Types, t => t.ToString() == parts[2]), x, z, unit);
        return true;
    }

    internal static bool TryMetres(string text, out float value)
    {
        bool read = int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int metres);
        value = metres;
        return read && Math.Abs(value) <= MapLimit;
    }

    private static bool TryPhase(string text, out FlightPhase? phase)
    {
        phase = null;
        if (text == NoPhase) return true;
        foreach (FlightPhase known in new[] { FlightPhase.Ground, FlightPhase.EnRoute, FlightPhase.Active, FlightPhase.Rtb })
            if (known.ToString() == text) phase = known;
        return phase.HasValue;
    }
}

// What one teammate has been told. Whether they have Task Board only shows by it getting through, so
// after a failure they are tried again, less and less often. One for each subject; `none` is what says there is nothing.
internal sealed class ShareLink
{
    private readonly string _none;

    internal ShareLink(string none = TaskMessage.Clear) => _none = none;

    internal const float FirstRetry = 30f, LastRetry = 300f;
    private string _told;
    private float _wait, _next;
    private bool _heard, _again;

    // Somebody who was never told anything need not hear that it has ended, except as a hello: that is how
    // two Task Boards find out about each other before either has a task to share.
    internal bool Due(string state, float now, bool hello = false) =>
        now >= _next && (state != _told || _again) && (state != _none || hello || _told != null && _told != _none);

    internal void Sent(string state)
    {
        _told = state;
        _again = false;
    }

    internal void Failed(float now)
    {
        // Whoever has Task Board may have got it all the same, and has to hear when it is over.
        _told = _heard && _told != null ? "" : null;
        _wait = _wait <= 0f ? FirstRetry : Math.Min(LastRetry, _wait * 2f);
        _next = now + _wait;
    }

    // Something came from them, so they do have it.
    internal void Heard()
    {
        _wait = 0f;
        _next = 0f;
        // They may not have been listening yet for what they were told before. Once, or the two would never stop.
        _again |= !_heard;
        _heard = true;
    }
}
