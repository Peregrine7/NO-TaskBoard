using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TaskBoard;

internal enum RequestTopic { Ask, Help, On, With, Unit, Mark, Load, Second, Third, Heirs, Lead, Bring, Done, Over }
// A task at a place, or something to do with the one who asks, wherever they are.
internal enum RequestKind { Task, Help, Join, Escort }

// What a transport is asked to bring. None for whatever it has.
internal enum Delivery { None, Capture, Resupply, NavalResupply, Repair, AirDefence }

// What one Task Board tells another about requests, beside the task its player has set (TaskMessage):
//   TB1 ASK 3 Strike -37500 26500     TB1 HELP 4     TB1 ON 7656119... 3     and TB1 ASK - and so on for none
//   TB1 WITH 5 Escort     TB1 UNIT 4182     TB1 MARK 3 4182     TB1 LOAD 3 Capture
// WITH asks others to join or escort the sender, apart from ASK so that 0.1.4 knows its last ASK is over.
// UNIT is the unit the sender's own task is about, and MARK the one request 3 is, by the number the game gives it.
// LOAD is what request 3, for a transport, is to bring.
//   TB1 SECOND 7 Transport -37500 26500 - Capture     TB1 THIRD 8 Strike -37500 26500 4182 -     TB1 SECOND 9 Join
// SECOND and THIRD are requests beyond the one in ASK and the one in WITH, all in one. Versions before 0.1.8 miss only these.
// They too are apart, so that older versions still get the task and its place.
//   TB1 HEIRS 7656119... 7656119...     TB1 LEAD 7656119...     TB1 BRING Capture
// HEIRS are those who joined the sender's mission, the first of them first: the first still flying leads it once the sender
// is gone. LEAD gives it to one of them right away. BRING is what the sender's own transport task is for.
//   TB1 DONE 3     TB1 OVER 6
// DONE: what request 3 asked for has been done, rather than taken back. OVER: so has the sender's own task, for those who joined
// it; the number only tells one time from the next.
// 0.1.5 also sends MORE and OWN, which nothing uses any longer.
// ON is whose request the sender has joined. A call for help is wherever its caller is, so it has no place.
// Versions without requests take these for nonsense and ignore them.
internal readonly struct RequestMessage
{
    private const string Version = "TB1", None = "-";
    internal static readonly RequestTopic[] Topics = { RequestTopic.Ask, RequestTopic.Help, RequestTopic.On, RequestTopic.With,
        RequestTopic.Unit, RequestTopic.Mark, RequestTopic.Load, RequestTopic.Second, RequestTopic.Third, RequestTopic.Heirs, RequestTopic.Lead, RequestTopic.Bring,
        RequestTopic.Done, RequestTopic.Over };

    internal readonly RequestTopic Topic;
    internal readonly int Number;           // tells one request from the next by the same player; 0 for none
    internal readonly FlightTask Task;
    internal readonly float X, Z;
    internal readonly ulong Owner;
    internal readonly bool Escort;          // or else joining, if there is no task
    internal readonly uint UnitId;          // 0 for none
    internal readonly Delivery Delivery;
    internal readonly ulong[] Players;      // null for none

    private RequestMessage(RequestTopic topic, int number = 0, FlightTask task = FlightTask.None, float x = 0f, float z = 0f, ulong owner = 0, bool escort = false,
        uint unit = 0, Delivery delivery = Delivery.None, ulong[] players = null)
    {
        Topic = topic;
        Number = number;
        Task = task;
        X = x;
        Z = z;
        Owner = owner;
        Escort = escort;
        UnitId = unit;
        Delivery = delivery;
        Players = players;
    }

    internal static string Ask(int number, FlightTask task, float x, float z) =>
        $"{Version} ASK {Text(number)} {task} {TaskMessage.Metres(x)} {TaskMessage.Metres(z)}";

    internal static string Help(int number) => $"{Version} HELP {Text(number)}";

    internal static string Complete(RequestTopic topic, int number) => $"{Version} {topic.ToString().ToUpperInvariant()} {Text(number)}";

    internal static string With(int number, bool escort) => $"{Version} WITH {Text(number)} {(escort ? "Escort" : "Join")}";

    internal static string Unit(uint unit) => $"{Version} UNIT {unit.ToString(CultureInfo.InvariantCulture)}";

    internal static string Mark(int number, uint unit) => $"{Version} MARK {Text(number)} {unit.ToString(CultureInfo.InvariantCulture)}";

    internal static string Load(int number, Delivery delivery) => $"{Version} LOAD {Text(number)} {delivery}";

    internal static string More(RequestTopic topic, int number, FlightTask task, float x, float z, uint unit, Delivery delivery) =>
        $"{Version} {topic.ToString().ToUpperInvariant()} {Text(number)} {task} {TaskMessage.Metres(x)} {TaskMessage.Metres(z)} "
        + $"{(unit == 0 ? None : unit.ToString(CultureInfo.InvariantCulture))} {(delivery == Delivery.None ? None : delivery.ToString())}";

    internal static string More(RequestTopic topic, int number, bool escort) =>
        $"{Version} {topic.ToString().ToUpperInvariant()} {Text(number)} {(escort ? "Escort" : "Join")}";

    internal static string Bring(Delivery delivery) => $"{Version} BRING {delivery}";

    internal static string Heirs(IReadOnlyList<ulong> players) =>
        players.Count == 0 ? Nothing(RequestTopic.Heirs) : $"{Version} HEIRS {string.Join(" ", players)}";

    internal static string Lead(ulong player) => $"{Version} LEAD {player.ToString(CultureInfo.InvariantCulture)}";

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
        if (parts.Length == 3 && parts[1] is ("DONE" or "OVER"))
        {
            if (!TryNumber(parts[2], out int done)) return false;
            message = new RequestMessage(parts[1] == "DONE" ? RequestTopic.Done : RequestTopic.Over, done);
            return true;
        }
        if (parts.Length == 3 && parts[1] == "UNIT")
        {
            if (!TryUnit(parts[2], out uint about)) return false;
            message = new RequestMessage(RequestTopic.Unit, unit: about);
            return true;
        }
        if (parts.Length == 4 && parts[1] == "MARK")
        {
            if (!TryNumber(parts[2], out int marked) || !TryUnit(parts[3], out uint about)) return false;
            message = new RequestMessage(RequestTopic.Mark, marked, unit: about);
            return true;
        }
        if (parts.Length > 1 && parts[1] is "SECOND" or "THIRD") return TryMore(parts[1] == "SECOND" ? RequestTopic.Second : RequestTopic.Third, parts, out message);
        if (parts.Length == 3 && parts[1] == "BRING")
        {
            Delivery bringing = Array.Find(Deliveries.All, d => d.ToString() == parts[2]);
            if (bringing == Delivery.None) return false;
            message = new RequestMessage(RequestTopic.Bring, delivery: bringing);
            return true;
        }
        if (parts.Length == 3 && parts[1] == "LEAD")
        {
            if (!TryPlayer(parts[2], out ulong lead)) return false;
            message = new RequestMessage(RequestTopic.Lead, owner: lead);
            return true;
        }
        if (parts.Length > 2 && parts[1] == "HEIRS")
        {
            var heirs = new ulong[parts.Length - 2];
            if (heirs.Length > JoinOrder.Most) return false;
            for (int i = 0; i < heirs.Length; i++)
                if (!TryPlayer(parts[i + 2], out heirs[i])) return false;
            message = new RequestMessage(RequestTopic.Heirs, players: heirs);
            return true;
        }
        if (parts.Length == 4 && parts[1] == "LOAD")
        {
            Delivery wanted = Array.Find(Deliveries.All, d => d.ToString() == parts[3]);
            if (!TryNumber(parts[2], out int loaded) || wanted == Delivery.None) return false;
            message = new RequestMessage(RequestTopic.Load, loaded, delivery: wanted);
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

    private static bool TryMore(RequestTopic topic, string[] parts, out RequestMessage message)
    {
        message = default;
        if (parts.Length is not (4 or 8) || !TryNumber(parts[2], out int number)) return false;
        if (parts.Length == 4)
        {
            if (parts[3] is not ("Escort" or "Join")) return false;
            message = new RequestMessage(topic, number, escort: parts[3] == "Escort");
            return true;
        }
        FlightTask task = Array.Find(FlightRules.Settable, t => t.ToString() == parts[3]);
        Delivery delivery = Array.Find(Deliveries.All, d => d.ToString() == parts[7]);
        uint unit = 0;
        if (task == FlightTask.None || !TaskMessage.TryMetres(parts[4], out float x) || !TaskMessage.TryMetres(parts[5], out float z)
            || parts[6] != None && !TryUnit(parts[6], out unit)
            || parts[7] != None && (delivery == Delivery.None || task != FlightTask.Transport)) return false;
        message = new RequestMessage(topic, number, task, x, z, unit: unit, delivery: delivery);
        return true;
    }

    private static bool TryUnit(string text, out uint unit) =>
        uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out unit) && unit > 0;

    private static bool TryPlayer(string text, out ulong player) =>
        ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out player) && player > 0;

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
}

// Who has joined your mission, the first of them first. By Steam ID.
internal sealed class JoinOrder
{
    // As many as fit in one message.
    internal const int Most = 6;
    private readonly List<ulong> _line = new();
    private readonly HashSet<ulong> _here = new();

    // Taking over from somebody: those who were behind you keep their places, though they have yet to follow you.
    internal void Seed(IEnumerable<ulong> line, ulong me)
    {
        _here.Clear();
        _line.Clear();
        foreach (ulong player in line)
            if (player != me && !_line.Contains(player)) _line.Add(player);
    }

    // Whoever leaves loses their place, and gets the last one on coming back.
    internal void Update(ICollection<ulong> now)
    {
        _line.RemoveAll(p => _here.Contains(p) && !now.Contains(p));
        _here.Clear();
        foreach (ulong player in now)
        {
            _here.Add(player);
            if (!_line.Contains(player)) _line.Add(player);
        }
    }

    internal List<ulong> Present()
    {
        List<ulong> present = _line.FindAll(_here.Contains);
        if (present.Count > Most) present.RemoveRange(Most, present.Count - Most);
        return present;
    }
}

internal static class Deliveries
{
    internal static readonly Delivery[] All = { Delivery.Capture, Delivery.Resupply, Delivery.NavalResupply, Delivery.Repair, Delivery.AirDefence };
    private static readonly Delivery[] OnLand = { Delivery.Capture, Delivery.Resupply, Delivery.Repair, Delivery.AirDefence }, AtSea = { Delivery.NavalResupply };

    // In the order of the menu.
    internal static Delivery[] For(bool water) => water ? AtSea : OnLand;

    // Nearly every vehicle counts a little towards a capture. APCs, IFVs and the like, which carry soldiers, are at 4 or more.
    internal static bool BringsTroops(float captureStrength) => captureStrength >= 4f;

    internal static string Name(Delivery delivery) => delivery switch
    {
        Delivery.Capture => "BASE CAPTURE",
        Delivery.Resupply => "RESUPPLY",
        Delivery.NavalResupply => "NAVAL RESUPPLY",
        Delivery.Repair => "REPAIR",
        Delivery.AirDefence => "AIR DEFENCE",
        _ => null
    };

    // What a server's few words on a transport task say it is for, such as "Capture Tyrzo Airbase" or "Repairs at Maris". The
    // first word that says so counts: a place may be called Supply Depot.
    // shortcut: goes by English words, until servers send the kind itself.
    internal static Delivery In(string text, bool ship)
    {
        (Delivery kind, int at) first = (Delivery.None, int.MaxValue);
        void Look(Delivery kind, params string[] words)
        {
            foreach (string word in words)
                if ((text ?? "").IndexOf(word, StringComparison.OrdinalIgnoreCase) is >= 0 and var at && at < first.at) first = (kind, at);
        }
        Look(Delivery.Capture, "capture", "troops");
        Look(ship ? Delivery.NavalResupply : Delivery.Resupply, "suppl", "rearm", "ammo", "munition");
        Look(Delivery.NavalResupply, "naval");
        Look(Delivery.Repair, "repair");
        Look(Delivery.AirDefence, "air defence", "air defense");
        return first.kind;
    }

    // Those words without what the title and the place beside it say already.
    internal static string Rest(string text, string place)
    {
        string rest = Regex.Replace(text, "^(capture|repairs?|(naval )?(re)?suppl(y|ies))( at| to| for)? ", "", RegexOptions.IgnoreCase);
        return place != null && place.StartsWith(rest, StringComparison.OrdinalIgnoreCase) ? "" : rest;
    }

    // For teammates without the mod: "Requesting a repair vehicle to Maris Airport Fd42".
    internal static string AskLine(Delivery delivery, in Where where, int players) =>
        What(delivery, where) is { } what ? $"Requesting {what}{RequestRules.Already(players)}" : null;

    // "Flying naval supplies to Fd42".
    internal static string Announcement(Delivery delivery, in Where where) => What(delivery, where) is { } what ? "Flying " + what : null;

    private static string What(Delivery delivery, in Where where) => delivery switch
    {
        Delivery.Capture => "troops to capture",
        Delivery.Resupply => "supplies to",
        Delivery.NavalResupply => "naval supplies to",
        Delivery.Repair => "a repair vehicle to",
        Delivery.AirDefence => "air defence to",
        _ => null
    } is { } what ? what + RequestRules.Place(where, " ", delivery == Delivery.Capture ? " the base near " : " ") : null;
}

internal static class RequestRules
{
    // On the screen of everybody on it, and of whoever asked.
    internal static string Complete(string name, in Where where) => $"{name}{Place(where, " at ", " at ")} complete";

    // How many a player can have at once, beside a call for help.
    internal const int Most = 3;
    internal const float HelpSeconds = 180f, UnassignedSeconds = 300f;
    // Flying the same task this close together counts as one.
    internal const float SameArea = 10000f;

    // `quiet` is how long since it was made, or since somebody was last on it.
    internal static bool Expired(bool help, bool joined, float quiet) =>
        help ? quiet >= HelpSeconds : !joined && quiet >= UnassignedSeconds;

    // CAP is over an area and an intercept is of something in it, but both are fighters there. Strikes, on ships too,
    // and SEAD in one area are one attack.
    internal static bool SameJob(FlightTask task, FlightTask other) =>
        task == other || task is FlightTask.Cap or FlightTask.Intercept && other is FlightTask.Cap or FlightTask.Intercept
        || task is FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip && other is FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip;

    // Flying one of these near a request is as good as having joined it. Anything else there is only nearby.
    internal static bool CountsAsJoined(FlightTask task) => task is FlightTask.Cap or FlightTask.Intercept or FlightTask.Transport;

    internal static bool Similar(FlightTask task, string airbase, FlightTask other, string otherAirbase, float apart) =>
        SameJob(task, other) && (apart <= SameArea || airbase != null && airbase == otherAirbase);

    // What players ask for before what the server suggests. Then help before anything else, and what nobody is on yet.
    internal static int Rank(bool help, bool joined, bool server = false) => (server ? 4 : 0) + (joined ? 2 : 0) + (help ? 0 : 1);

    // Requests this close together are parts of one, such as a strike and the capture that follows it.
    internal const float SameSpot = 2000f;

    // Deliveries to one airbase are as well, at whichever end of it they were asked for.
    internal static bool Together(FlightTask task, in Where at, FlightTask other, in Where otherAt, float apart) => apart <= SameSpot
        || task == FlightTask.Transport && other == task && at.Name != null && at.Name == otherAt.Name && at.Side == null && otherAt.Side == null;

    // The order the parts are done in: look, clear the way, attack, then bring what comes after.
    internal static int Step(FlightTask task) => task switch
    {
        FlightTask.Recon => 0,
        FlightTask.Strike or FlightTask.AntiShip or FlightTask.DroneStrike => 2,
        FlightTask.Csar => 3,
        FlightTask.Transport => 4,
        _ => 1
    };

    internal static string HelpLine(in Where where) => "I need help" + Place(where, " near ") + "!";

    // A request, for teammates without the mod, and how many are on it already.
    internal static string AskLine(FlightTask task, in Where where, int players = 0) => "Requesting " + (What(task) ?? "support")
        + Place(where, task == FlightTask.Transport ? " to " : task is FlightTask.Strike or FlightTask.DroneStrike ? " on " : " at ")
        + Already(players);

    // The same for joining or escorting whoever asks. `where` is their destination, or for an escort where they are.
    internal static string WithLine(bool escort, FlightTask task, in Where where, int players) =>
        (escort ? "Requesting an escort" : "Looking for wingmen") + (What(task) is { } what ? " for " + what : "")
        + Place(where, " near ") + Already(players);

    internal static string Already(int players) => players > 0 ? $" ({players} already on it)" : "";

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

    // `alone` goes before a grid reference without a name.
    internal static string Place(in Where where, string at, string alone = null) =>
        where.Grid.Length == 0 ? ""
        : where.Name == null ? (alone ?? (at == " to " ? at : " near ")) + where.Grid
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
