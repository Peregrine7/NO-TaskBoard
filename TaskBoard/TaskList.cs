using System.Collections.Generic;

namespace TaskBoard;

// Several players on the same task in the same area.
internal sealed class TaskGroup
{
    internal FlightTask Task;
    internal GlobalPosition? Position;
    internal string Place, Airbase;
    internal bool Chosen;       // by at least one of them, rather than worked out
    internal int Players;
    internal readonly List<ListItem> Members = new();

    // Says what the transports are for when all of them are for the same.
    internal string Name
    {
        get
        {
            List<ListItem> transports = Members.FindAll(m => m.Entry.Intent.Task == FlightTask.Transport && !m.Entry.Covers);
            return Task == FlightTask.Transport && transports.Count > 0 && transports.TrueForAll(m => m.Entry.Delivery == transports[0].Entry.Delivery)
                ? transports[0].Entry.TaskName : FlightRules.Name(Task);
        }
    }
}

// One row of either list: an aircraft, a request, a task that players are on, or only some text.
internal sealed class ListItem
{
    internal FlightEntry Entry;
    internal TaskRequest Request;
    internal TaskGroup Group;
    internal string Text;
    internal bool Heading;
    internal int Depth;
}

// The TASK LIST page: what players ask for and are doing, then what nobody chose, each with its players underneath.
internal static class TaskList
{
    private static readonly HashSet<FlightEntry> Used = new();
    private static readonly List<TaskGroup> Groups = new();

    internal static void Build(List<ListItem> items)
    {
        items.Clear();
        Used.Clear();
        items.Add(new ListItem { Text = "PLAYER REQUESTS", Heading = true });
        if (!TaskRequests.All.Exists(r => !IsServers(r))) items.Add(new ListItem { Text = "No requests" });
        AddRequests(items, false);
        // Below the players' own, but whoever is on one of these is listed there and not under the tasks.
        var auto = new List<ListItem>();
        AddRequests(auto, true);
        Collect();

        items.Add(new ListItem { Text = "PLAYER TASKS", Heading = true });
        if (!Groups.Exists(g => g.Chosen)) items.Add(new ListItem { Text = "No player tasks" });
        AddTasks(items, true);
        // Nobody chose the rest: the server suggests it, or it is worked out from what they are doing. Often there is none.
        if (auto.Count > 0) items.Add(new ListItem { Text = "AUTO REQUESTS", Heading = true });
        items.AddRange(auto);
        if (Groups.Exists(g => !g.Chosen)) items.Add(new ListItem { Text = "AUTO TASKS", Heading = true });
        AddTasks(items, false);
    }

    private static void AddTasks(List<ListItem> items, bool chosen)
    {
        foreach (TaskGroup group in Groups)
        {
            if (group.Chosen != chosen) continue;
            items.Add(new ListItem { Group = group });
            items.AddRange(group.Members);
        }
    }

    // Once a player asks for another part of it, it is one of theirs.
    private static bool IsServers(TaskRequest request) => request.Server && request.Parts == null;

    private static void AddRequests(List<ListItem> items, bool servers)
    {
        foreach (TaskRequest request in TaskRequests.All)
        {
            if (!request.Leads || IsServers(request) != servers) continue;
            items.Add(new ListItem { Request = request });
            // Whoever wants company comes first, with what they are doing, and those with them under them.
            if (request.Kind is (RequestKind.Join or RequestKind.Escort) && request.Maker != null)
                AddWithFollowers(items, FlightBoard.Entries.IndexOf(request.Maker));
            foreach (TaskRequest part in request.Parts ?? new List<TaskRequest> { request })
                foreach (FlightEntry entry in part.Joined) AddWithFollowers(items, FlightBoard.Entries.IndexOf(entry));
        }
    }

    // An aircraft and whoever follows it, who come straight after it and further in.
    private static void AddWithFollowers(List<ListItem> items, int first)
    {
        List<FlightEntry> entries = FlightBoard.Entries;
        for (int i = first; i >= 0 && i < entries.Count && (i == first || entries[i].Depth > entries[first].Depth); i++)
            if (Used.Add(entries[i])) items.Add(new ListItem { Entry = entries[i], Depth = entries[i].Depth - entries[first].Depth + 1 });
    }

    private static void Collect()
    {
        Groups.Clear();
        List<FlightEntry> entries = FlightBoard.Entries;
        for (int first = 0, next; first < entries.Count; first = next)
        {
            // Somebody and their followers stay together. The first who is on a task of their own says which.
            FlightEntry sample = null, any = null;
            for (next = first; next < entries.Count && (next == first || entries[next].Depth > 0); next++)
            {
                FlightEntry entry = entries[next];
                if (Used.Contains(entry) || !IsShown(entry)) continue;
                any ??= entry;
                if (entry.Intent.Task != FlightTask.Escort) sample ??= entry;
            }
            if (any == null) continue;
            sample ??= Used.Contains(entries[first]) ? any : entries[first];

            string airbase = sample.Position.HasValue ? PlaceNames.Describe(sample.Position.Value, sample.Intent.Task).Name : null;
            TaskGroup group = Groups.Find(g => g.Position.HasValue && sample.Position.HasValue
                && RequestRules.Similar(g.Task, g.Airbase, sample.Intent.Task, airbase, TaskRequests.Flat(g.Position.Value - sample.Position.Value)));
            if (group == null)
                Groups.Add(group = new TaskGroup { Task = sample.Intent.Task, Position = sample.Position, Airbase = airbase, Place = sample.Destination ?? "" });
            else if (group.Task != sample.Intent.Task && sample.Intent.Task is FlightTask.Cap or FlightTask.Sead)
            {
                // Intercepts in the same area go under the CAP, and strikes under the SEAD.
                group.Task = sample.Intent.Task;
                group.Position = sample.Position;
                group.Airbase = airbase;
                group.Place = sample.Destination ?? "";
            }
            int before = group.Members.Count;
            AddWithFollowers(group.Members, first);
            for (int i = before; i < group.Members.Count; i++)
            {
                if (group.Members[i].Entry.Human) group.Players++;
                group.Chosen |= group.Members[i].Entry.Chosen;
            }
        }
    }

    // Not the AI, nor anybody on their way home, nor parked, unless they have said what they will be doing.
    internal static bool IsShown(FlightEntry entry) =>
        entry.Human && entry.Intent.Task is not (FlightTask.None or FlightTask.Rtb) && entry.Intent.Phase != FlightPhase.Rtb
        // Troops on the ground at a base to take are at work.
        && (entry.Intent.Phase != FlightPhase.Ground || entry.Chosen || entry.Delivery == Delivery.Capture);
}
