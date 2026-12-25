using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TaskBoard;

// A shared task as an ordinary team chat line, readable without the mod:
//   [TASK] CAP Fd42 EN ROUTE 6 MIN     [TASK] CAP Fd42 RTB     [TASK] LANDED     [TASK] CLEAR
internal static class TaskMessage
{
    internal const string Clear = "[TASK] CLEAR";
    // Down again after the mission. What the mission was no longer matters.
    internal const string Landed = "[TASK] LANDED";
    private const string LandedBefore = "[TASK] ON GROUND";     // what the first builds with sharing sent

    // The sender has no task any more.
    internal static bool Ends(string message) => message is Clear or Landed or LandedBefore;

    private static readonly FlightTask[] Tasks =
    {
        FlightTask.Strike, FlightTask.Sead, FlightTask.AntiShip, FlightTask.Intercept, FlightTask.Cap,
        FlightTask.Recon, FlightTask.Transport
    };
    private static readonly FlightPhase[] Phases =
        { FlightPhase.Ground, FlightPhase.EnRoute, FlightPhase.Active, FlightPhase.Rtb };
    private static readonly Regex Shape = new(
        @"^\[TASK\] (?<task>[A-Z-]{3,10}) (?<grid>[A-Z][a-j][0-9]{2,3})(?: (?<phase>ON GROUND|EN ROUTE|ACTIVE|RTB)(?: <?[0-9]{1,3} MIN)?)?$",
        RegexOptions.CultureInvariant);

    // [TASK] ESCORT [@7656119...] ACTIVE: the game shows its own [@id] mentions as the player's name.
    private static readonly Regex FollowShape = new(
        @"^\[TASK\] (?<role>ESCORT|JOIN) \[@(?<id>[0-9]{1,20})\](?: (?<phase>ON GROUND|EN ROUTE|ACTIVE|RTB)(?: <?[0-9]{1,3} MIN)?)?$",
        RegexOptions.CultureInvariant);

    internal static string FollowState(bool escort, ulong leader, FlightPhase? phase) =>
        $"[TASK] {(escort ? "ESCORT" : "JOIN")} [@{leader}]" + (phase.HasValue ? " " + FlightRules.Name(phase.Value) : "");

    internal static bool TryParseFollow(string text, out bool escort, out ulong leader, out FlightPhase? phase)
    {
        escort = false;
        leader = 0;
        phase = null;
        if (string.IsNullOrEmpty(text) || text.Length > 96) return false;
        Match match = FollowShape.Match(text);
        if (!match.Success || !ulong.TryParse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out leader))
            return false;
        escort = match.Groups["role"].Value == "ESCORT";
        phase = Phase(match);
        return true;
    }

    private static FlightPhase? Phase(Match match) => match.Groups["phase"].Success
        ? Array.Find(Phases, p => FlightRules.Name(p) == match.Groups["phase"].Value) : null;

    // Everything but the ETA: a new message is worth sending only when this changes.
    internal static string State(FlightTask task, string grid, FlightPhase? phase) =>
        $"[TASK] {FlightRules.Name(task)} {grid}" + (phase.HasValue ? " " + FlightRules.Name(phase.Value) : "");

    internal static string WithEta(string state, int? minutes) =>
        minutes.HasValue ? $"{state} {Math.Min(999, Math.Max(1, minutes.Value))} MIN" : state;

    internal static bool TryParse(string text, out FlightTask task, out string grid, out FlightPhase? phase)
    {
        task = FlightTask.None;
        grid = null;
        phase = null;
        if (string.IsNullOrEmpty(text) || text.Length > 64) return false;
        Match match = Shape.Match(text);
        if (!match.Success) return false;
        task = Array.Find(Tasks, t => FlightRules.Name(t) == match.Groups["task"].Value);
        if (task == FlightTask.None) return false;
        grid = match.Groups["grid"].Value;
        phase = Phase(match);
        return true;
    }

    // The centre of a 1 km map square: the reverse of the game's GridLabels.GetGridPosition.
    internal static (float x, float z) GridCentre(string grid, int offsetX, int offsetY)
    {
        int row = (grid[0] - 'A') * 10 + (grid[1] - 'a');
        int column = int.Parse(grid.Substring(2), CultureInfo.InvariantCulture);
        return (column * 1000f + 500f - offsetX, offsetY - row * 1000f - 500f);
    }

    // Straight-line minutes to go at cruise speed, so it is right from take-off on.
    internal static int? Eta(float distance, float cruise) =>
        cruise < 1f ? null : Math.Max(1, (int)Math.Ceiling(distance / cruise / 60f));
}

// When to send. The server allows five chat messages in 30 seconds and penalises more, so this keeps to
// three, leaves the rest for the player's own chat, and waits for a state to settle before telling anyone.
internal sealed class ShareSchedule
{
    internal const int Limit = 3;
    internal const float Window = 30f;
    private readonly Queue<float> _sent = new();
    private string _wanted = "";
    private float _since;

    internal string LastSent { get; private set; } = "";

    // An empty state means there is nothing to share, which itself needs telling after a share.
    internal bool Due(string state, float settle, float now)
    {
        if (state != _wanted)
        {
            _wanted = state;
            _since = now;
        }
        if (state == LastSent || now - _since < settle) return false;
        while (_sent.Count > 0 && now - _sent.Peek() > Window) _sent.Dequeue();
        return _sent.Count < Limit;
    }

    internal void Sent(string state, float now)
    {
        LastSent = state;
        _sent.Enqueue(now);
    }
}
