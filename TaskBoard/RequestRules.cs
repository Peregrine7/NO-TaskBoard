using System;
using System.Collections.Generic;
using System.Globalization;

namespace TaskBoard;

internal enum RequestTopic { Ask, Help, On, With }
// A task at a place, or something to do with the one who asks, wherever they are.
internal enum RequestKind { Task, Help, Join, Escort }

// What one Task Board tells another about requests, beside the task its player has set (TaskMessage):
//   TB1 ASK 3 Strike -37500 26500     TB1 HELP 4     TB1 ON 7656119... 3     and TB1 ASK - and so on for none
//   TB1 WITH 5 Escort
// WITH asks others to join or escort the sender, apart from ASK so that 0.1.4 knows its last ASK is over.
// 0.1.5 also sends MORE and OWN, which nothing uses any longer.
// ON is whose request the sender has joined. A call for help is wherever its caller is, so it has no place.
// Versions without requests take these for nonsense and ignore them.
internal readonly struct RequestMessage
{
    private const string Version = "TB1", None = "-";
    internal static readonly RequestTopic[] Topics = { RequestTopic.Ask, RequestTopic.Help, RequestTopic.On, RequestTopic.With };

    internal readonly RequestTopic Topic;
    internal readonly int Number;           // tells one request from the next by the same player; 0 for none
    internal readonly FlightTask Task;
    internal readonly float X, Z;
    internal readonly ulong Owner;
    internal readonly bool Escort;

    private RequestMessage(RequestTopic topic, int number = 0, FlightTask task = FlightTask.None, float x = 0f, float z = 0f, ulong owner = 0, bool escort = false)
    {
        Topic = topic;
        Number = number;
        Task = task;
        X = x;
        Z = z;
        Owner = owner;
        Escort = escort;
    }

    internal static string Ask(int number, FlightTask task, float x, float z) =>
        $"{Version} ASK {Text(number)} {task} {TaskMessage.Metres(x)} {TaskMessage.Metres(z)}";

    internal static string Help(int number) => $"{Version} HELP {Text(number)}";

    internal static string With(int number, bool escort) => $"{Version} WITH {Text(number)} {(escort ? "Escort" : "Join")}";

    internal static string On(ulong owner, int number) =>
        $"{Version} ON {owner.ToString(CultureInfo.InvariantCulture)} {Text(number)}";

    internal static string Nothing(RequestTopic topic) => $"{Version} {topic.ToString().ToUpperInvariant()} {None}";

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    // Comes from another computer, so anything that is not exactly right is refused.
    internal static bool TryParse(string text, out RequestMessage message)
    {
        message = default;
        if (string.IsNullOrEmpty(text) || text.Length > TaskMessage.MaxLength) return false;
        foreach (RequestTopic topic in Topics)
        {
            if (text != Nothing(topic)) continue;
            message = new RequestMessage(topic);
            return true;
        }
        string[] parts = text.Split(' ');
        if (parts[0] != Version) return false;
        if (parts.Length == 6 && parts[1] == "ASK")
        {
            FlightTask task = Array.Find(FlightRules.Settable, t => t.ToString() == parts[3]);
            if (!TryNumber(parts[2], out int asked) || task == FlightTask.None
                || !TaskMessage.TryMetres(parts[4], out float x) || !TaskMessage.TryMetres(parts[5], out float z)) return false;
            message = new RequestMessage(RequestTopic.Ask, asked, task, x, z);
            return true;
        }
        if (parts.Length == 3 && parts[1] == "HELP")
        {
            if (!TryNumber(parts[2], out int called)) return false;
            message = new RequestMessage(RequestTopic.Help, called);
            return true;
        }
        if (parts.Length == 4 && parts[1] == "WITH")
        {
            if (!TryNumber(parts[2], out int with) || parts[3] is not ("Escort" or "Join")) return false;
            message = new RequestMessage(RequestTopic.With, with, escort: parts[3] == "Escort");
            return true;
        }
        if (parts.Length != 4 || parts[1] != "ON" || !TryNumber(parts[3], out int joined)
            || !ulong.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out ulong owner) || owner == 0) return false;
        message = new RequestMessage(RequestTopic.On, joined, owner: owner);
        return true;
    }

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
}

internal static class RequestRules
{
    internal const float HelpSeconds = 180f, UnassignedSeconds = 900f;
    // Flying the same task this close together counts as one.
    internal const float SameArea = 10000f;

    // `quiet` is how long since it was made, or since somebody was last on it.
    internal static bool Expired(bool help, bool joined, float quiet) =>
        help ? quiet >= HelpSeconds : !joined && quiet >= UnassignedSeconds;

    internal static bool Similar(FlightTask task, string airbase, FlightTask other, string otherAirbase, float apart) =>
        task == other && (apart <= SameArea || airbase != null && airbase == otherAirbase);

    // Help before anything else, then what nobody is on yet.
    internal static int Rank(bool help, bool joined) => (joined ? 2 : 0) + (help ? 0 : 1);

    internal static string HelpLine(in Where where) => "I need help" + Place(where, " near ") + "!";

    // A request, for teammates without the mod, and how many are on it already.
    internal static string AskLine(FlightTask task, in Where where, int players = 0) => "Requesting " + (What(task) ?? "support")
        + Place(where, task == FlightTask.Transport ? " to " : task is FlightTask.Strike or FlightTask.DroneStrike ? " on " : " at ")
        + Already(players);

    // The same for joining or escorting whoever asks. `where` is their destination, or for an escort where they are.
    internal static string WithLine(bool escort, FlightTask task, in Where where, int players) =>
        (escort ? "Requesting an escort" : "Looking for wingmen") + (What(task) is { } what ? " for " + what : "")
        + Place(where, " near ") + Already(players);

    private static string Already(int players) => players > 0 ? $" ({players} already on it)" : "";

    private static string What(FlightTask task) => task switch
    {
        FlightTask.Strike => "a strike",
        FlightTask.Sead => "SEAD",
        FlightTask.AntiShip => "a ship strike",
        FlightTask.DroneStrike => "a drone strike",
        FlightTask.Intercept => "an intercept",
        FlightTask.Cap => "CAP",
        FlightTask.DroneCap => "drone CAP",
        FlightTask.Awacs => "AWACS",
        FlightTask.MissileDefence => "missile defence",
        FlightTask.Recon => "recon",
        FlightTask.Transport => "a transport",
        FlightTask.Csar => "a pilot rescue",
        _ => null
    };

    private static string Place(in Where where, string at) =>
        where.Grid.Length == 0 ? ""
        : where.Name == null ? (at == " to " ? at : " near ") + where.Grid
        : where.Side != null ? $" {where.Side} of {where.Name} {where.Grid}" : $"{at}{where.Name} {where.Grid}";
}

// A task the server suggests, and how a server with such tasks is asked for them and answers (docs/SERVER.md):
//   TB1 LIST 12     and then     TB1 SAME, or TB1 LIST 13 with a line for each:     3|Sead|12000|-4500|-|Radar +3
internal readonly struct ServerTask
{
    // In place of the Steam ID of whoever made a request.
    internal const ulong Owner = 1;
    private const int MaxListed = 20, MaxText = 40, MaxAnswer = 1300;
    private const string Start = "TB1 LIST ";

    internal readonly int Number;
    internal readonly FlightTask Task;
    internal readonly float X, Z;
    internal readonly uint Unit;            // what it is about, if that moves; 0 for a place
    internal readonly string Text;

    private ServerTask(int number, FlightTask task, float x, float z, uint unit, string text)
    {
        Number = number;
        Task = task;
        X = x;
        Z = z;
        Unit = unit;
        Text = text;
    }

    internal static string List(int revision) => Start + revision.ToString(CultureInfo.InvariantCulture);

    // False for anything but a list, such as that it is still the same. The revision is 0 while the server has none.
    internal static bool TryParse(string answer, List<ServerTask> tasks, out int revision)
    {
        tasks.Clear();
        revision = 0;
        if (answer == null || answer.Length > MaxAnswer) return false;
        string[] lines = answer.Split('\n');
        if (!lines[0].StartsWith(Start, StringComparison.Ordinal)
            || !int.TryParse(lines[0].Substring(Start.Length), NumberStyles.None, CultureInfo.InvariantCulture, out revision)) return false;
        for (int i = 1; i < lines.Length && tasks.Count < MaxListed; i++)
            // One this version cannot read, such as a newer kind of task, does not take the others with it.
            if (TryParse(lines[i], out ServerTask task) && !tasks.Exists(t => t.Number == task.Number)) tasks.Add(task);
        return true;
    }

    private static bool TryParse(string line, out ServerTask task)
    {
        task = default;
        string[] parts = line.Split('|');
        if (parts.Length != 6 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number == 0) return false;
        FlightTask kind = Array.Find(FlightRules.Settable, t => t.ToString() == parts[1]);
        uint unit = 0;
        if (kind == FlightTask.None || !TaskMessage.TryMetres(parts[2], out float x) || !TaskMessage.TryMetres(parts[3], out float z)
            || parts[4] != "-" && !uint.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out unit)) return false;
        task = new ServerTask(number, kind, x, z, unit, Clean(parts[5]));
        return true;
    }

    // A server's text cannot add its own formatting, nor run over the list.
    private static string Clean(string text)
    {
        var clean = new System.Text.StringBuilder();
        foreach (char c in text)
        {
            if (clean.Length == MaxText) break;
            clean.Append(c switch { '<' => '(', '>' => ')', _ => char.IsControl(c) ? ' ' : c });
        }
        return clean.ToString().Trim();
    }
}
