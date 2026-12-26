using System;
using System.Globalization;

namespace TaskBoard;

internal enum RequestTopic { Ask, Help, On, With, More, Own }
// A task at a place, or something to do with the one who asks, wherever they are.
internal enum RequestKind { Task, Help, Join, Escort }

// What one Task Board tells another about requests, beside the task its player has set (TaskMessage):
//   TB1 ASK 3 Strike -37500 26500     TB1 HELP 4     TB1 ON 7656119... 3     and TB1 ASK - and so on for none
//   TB1 WITH 5 Escort     TB1 MORE 3 Vehicles 2     TB1 OWN Cap Km40
// WITH asks others to join or escort the sender, apart from ASK so that 0.1.4 knows its last ASK is over.
// MORE is the option of request 3 and how many players it wants, OWN the option of the sender's own task. Both
// are apart from what they add to, which older versions then still understand.
// ON is whose request the sender has joined. A call for help is wherever its caller is, so it has no place.
// Versions without requests take these for nonsense and ignore them.
internal readonly struct RequestMessage
{
    private const string Version = "TB1", None = "-";
    internal static readonly RequestTopic[] Topics = { RequestTopic.Ask, RequestTopic.Help, RequestTopic.On, RequestTopic.With,
        RequestTopic.More, RequestTopic.Own };

    internal readonly RequestTopic Topic;
    internal readonly int Number;           // tells one request from the next by the same player; 0 for none
    internal readonly FlightTask Task;
    internal readonly float X, Z;
    internal readonly ulong Owner;
    internal readonly bool Escort;
    internal readonly TaskOption Option;
    internal readonly int Wanted;           // players; 0 for any number

    private RequestMessage(RequestTopic topic, int number = 0, FlightTask task = FlightTask.None, float x = 0f, float z = 0f, ulong owner = 0, bool escort = false,
        TaskOption option = TaskOption.None, int wanted = 0)
    {
        Topic = topic;
        Number = number;
        Task = task;
        X = x;
        Z = z;
        Owner = owner;
        Escort = escort;
        Option = option;
        Wanted = wanted;
    }

    internal static string Ask(int number, FlightTask task, float x, float z) =>
        $"{Version} ASK {Text(number)} {task} {TaskMessage.Metres(x)} {TaskMessage.Metres(z)}";

    internal static string Help(int number) => $"{Version} HELP {Text(number)}";

    internal static string With(int number, bool escort) => $"{Version} WITH {Text(number)} {(escort ? "Escort" : "Join")}";

    internal static string More(int number, TaskOption option, int wanted) =>
        option == TaskOption.None && wanted == 0 ? Nothing(RequestTopic.More)
        : $"{Version} MORE {Text(number)} {(option == TaskOption.None ? None : option.ToString())} {Text(wanted)}";

    internal static string Own(FlightTask task, TaskOption option) =>
        option == TaskOption.None ? Nothing(RequestTopic.Own) : $"{Version} OWN {task} {option}";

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
        if (parts.Length == 5 && parts[1] == "MORE")
        {
            TaskOption option = TaskOption.None;
            if (!TryNumber(parts[2], out int more) || parts[3] != None && !TaskOptions.TryParse(parts[3], out option)
                || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out int wanted)
                || wanted > TaskOptions.MostWanted) return false;
            message = new RequestMessage(RequestTopic.More, more, option: option, wanted: wanted);
            return true;
        }
        if (parts.Length == 4 && parts[1] == "OWN")
        {
            FlightTask task = Array.Find(FlightRules.Settable, t => t.ToString() == parts[2]);
            if (!TaskOptions.TryParse(parts[3], out TaskOption option) || Array.IndexOf(TaskOptions.For(task), option) < 0) return false;
            message = new RequestMessage(RequestTopic.Own, task: task, option: option);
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

    // Whether a request has the players it wants, or anybody at all if it does not say how many. `taken` leaves out
    // whoever made it unless they joined it; `players` counts them too, once somebody has.
    internal static bool Covered(int wanted, int taken, int players) => wanted > 0 ? taken >= wanted : players > 0;

    // Help before anything else, then what still needs players.
    internal static int Rank(bool help, bool joined) => (joined ? 2 : 0) + (help ? 0 : 1);

    internal static string HelpLine(in Where where) => "I need help" + Place(where, " near ") + "!";

    // A request, for teammates without the mod, and how many are on it already.
    internal static string AskLine(FlightTask task, in Where where, int players = 0,
        TaskOption option = TaskOption.None, int wanted = 0) => "Requesting " + (What(task) ?? "support")
        + Place(where, task == FlightTask.Transport ? " to " : task is FlightTask.Strike or FlightTask.DroneStrike ? " on " : " at ")
        + TaskOptions.Note(option, wanted, players);

    // The same for joining or escorting whoever asks. `where` is their destination, or for an escort where they are.
    internal static string WithLine(bool escort, FlightTask task, in Where where, int players, int wanted = 0) =>
        (escort ? "Requesting an escort" : "Looking for wingmen") + (What(task) is { } what ? " for " + what : "")
        + Place(where, " near ") + TaskOptions.Note(TaskOption.None, wanted, players);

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
