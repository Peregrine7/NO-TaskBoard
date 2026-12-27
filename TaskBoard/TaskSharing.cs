using System;
using System.Collections.Generic;
using NuclearOption.Chat;
using NuclearOption.Networking;
using Steamworks;
using UnityEngine;

namespace TaskBoard;

// Shares the task you set with teammates who have Task Board, from game to game through Steam, so it works
// on any server. Everybody else gets one line of team chat when you set a task, and nothing after that.
// The TEAM CHAT button is for that line only; ShareWithTaskBoard is for your teammates' Task Boards.
internal static class TaskSharing
{
    private const float RequestSeconds = 60f, AnnounceAfter = 2f, AnnounceWithin = 20f, RepeatAfter = 60f;
    // For each teammate, your task and then the topics of RequestMessage.
    private static readonly Dictionary<Player, ShareLink[]> Links = new();
    private static readonly Dictionary<ulong, float> Requests = new();
    private static readonly List<Player> Gone = new();
    private static readonly List<ulong> Answered = new();
    private static readonly List<(ulong from, string text)> Messages = new();
    // Who has been heard from since the game was started: they have Task Board.
    private static readonly HashSet<ulong> Known = new();
    private static bool _listening, _warned, _linked;

    // The line of team chat waiting to be posted, and the last one that was.
    private static SetTask _announce;
    private static float _announceFrom, _announcedAt;
    private static string _announced;

    // Requests waiting for their line of team chat, a while apart.
    // A call for help waits for nothing but the last call.
    private const float AskEvery = 30f, AskWithin = 60f;
    private static readonly List<(TaskRequest request, float from)> Asking = new();
    private static float _asked = -AskEvery, _called = -AskEvery;

    internal static void Announce(TaskRequest request)
    {
        // Some servers tell everybody else themselves.
        if (!Plugin.ShareTask.Value || ServerLink.PassesOn) return;
        // Help does not wait for a request made before it.
        Asking.Insert(request.Help ? 0 : Asking.Count, (request, Time.unscaledTime + (request.Help ? 0.5f : AnnounceAfter)));
    }

    private static void PostRequest()
    {
        float now = Time.unscaledTime;
        Asking.RemoveAll(a => !Plugin.ShareTask.Value || !PlayerSettings.chatEnabled || !TaskRequests.IsCurrent(a.request) || now > a.from + AskWithin);
        if (Asking.Count == 0 || now < Asking[0].from) return;
        TaskRequest request = Asking[0].request;
        if (now - (request.Help ? _called : _asked) < AskEvery) return;
        // Company is for what they are doing. Those joining them go where they are going, if that is known.
        FlightEntry maker = request.Kind is RequestKind.Join or RequestKind.Escort ? request.Maker : null;
        FlightTask task = maker != null ? maker.Intent.Task : request.Task;
        Where where = PlaceNames.Describe(request.Kind == RequestKind.Join && maker is { Position: not null, Area: false }
            ? maker.Position.Value : request.Position, task);
        string text = Line(where);
        // Too long for one chat message with the name of the place: the grid reference alone, then.
        if (text.Length > TaskMessage.MaxLength) text = Line(new Where(where.Grid));
        if (NetworkSceneSingleton<ChatManager>.i == null || !ChatManager.CanSend(text, false, false)) return;
        Asking.RemoveAt(0);
        if (request.Help) _called = now;
        else _asked = now;
        ChatManager.SendChatMessage(text, false);

        string Line(in Where place) => request.Kind switch
        {
            RequestKind.Help => RequestRules.HelpLine(place),
            RequestKind.Task => RequestRules.AskLine(task, place, request.Players + request.Nearby),
            _ => RequestRules.WithLine(request.Kind == RequestKind.Escort, task, place, request.Players + request.Nearby)
        };
    }

    // You have just set this task. Waits a moment, so that a slip put right at once is not posted as well.
    internal static void Announce(SetTask own)
    {
        _announce = Plugin.ShareTask.Value && !ServerLink.PassesOn ? own : null;
        _announceFrom = Time.unscaledTime + AnnounceAfter;
    }

    private static void Post(SetTask own)
    {
        float now = Time.unscaledTime;
        if (_announce == null || now < _announceFrom) return;
        // Cleared, replaced or chat turned off, or chat has been busy for so long that it is old news.
        if (_announce != own || !Plugin.ShareTask.Value || !PlayerSettings.chatEnabled || now > _announceFrom + AnnounceWithin)
        {
            _announce = null;
            return;
        }
        string text = null;
        if (own.Leader is null)
        {
            Where where = PlaceNames.Describe(own.Position, own.Task);
            if (where.Grid.Length > 0) text = FlightRules.Announcement(own.Task, where);
        }
        // The game shows [@id] as the player's name.
        else if (Mention(own.Leader) is { } leader)
            text = own.Escort ? "Escorting " + leader : FlightRules.Joining(own.Task, leader);
        if (text != null && own.Aircraft != null && own.Aircraft.definition != null)
        {
            string airframe = own.Aircraft.definition.unitName, plain = text;
            text = FlightRules.WithAirframe(airframe, plain);
            // Too long for one chat message with the name of the place: the grid reference alone, then.
            if (text.Length > TaskMessage.MaxLength && own.Leader is null)
                text = FlightRules.WithAirframe(airframe, FlightRules.Announcement(own.Task, PlaceNames.Describe(own.Position, own.Task).Grid));
        }
        if (text == null || text == _announced && now - _announcedAt < RepeatAfter)
        {
            _announce = null;
            return;
        }
        if (NetworkSceneSingleton<ChatManager>.i == null || !ChatManager.CanSend(text, false, false)) return;
        _announce = null;
        _announced = text;
        _announcedAt = now;
        ChatManager.SendChatMessage(text, false);
    }

    private static string Mention(UnityEngine.Object leader) => leader switch
    {
        Player player when player != null && player.SteamID != 0 => player.MentionArg,
        Aircraft aircraft when aircraft != null && aircraft.definition != null =>
            "an AI " + FlightRules.Nickname(aircraft.definition.unitName),
        _ => null
    };

    internal static void Reset()
    {
        _announce = null;
        _announced = null;
        Asking.Clear();
        Links.Clear();
        Requests.Clear();
        Pings.Active.Clear();
        Since.Clear();
        Array.Clear(Server, 0, Server.Length);
    }

    // What came in the last moments of a mission says nothing about the next one, where the same numbers are other units.
    internal static void DropUnread()
    {
        try
        {
            if (!SteamLink.Ready) return;
            SteamLink.Read(Messages);
            Messages.Clear();
        }
        catch (Exception e)
        {
            if (!_warned) Plugin.Logger.LogWarning("Task sharing: " + e);
            _warned = true;
        }
    }

    // What a server that passes things on was told last, of each of these. A call for help goes first.
    private static readonly RequestTopic[] ServerTopics = { RequestTopic.Help, RequestTopic.With, RequestTopic.Ask };
    private static readonly ShareLink[] Server = new ShareLink[ServerTopics.Length + 1];
    private static float _serverNext;

    // In place of the lines of team chat, so the TEAM CHAT button is for this too.
    private static void TellServer(SetTask own, FlightEntry mine)
    {
        float now = Time.unscaledTime;
        // Not at once after the last one: a server refuses what comes too fast.
        if (now < _serverNext || !ServerLink.PassesOn) return;
        for (int i = 0; i < Server.Length; i++)
        {
            bool task = i == ServerTopics.Length;
            string state = !Plugin.ShareTask.Value ? task ? TaskMessage.Clear : RequestMessage.Nothing(ServerTopics[i])
                : task ? State(own, mine, true) : TaskRequests.State(ServerTopics[i]);
            // Said once in any case, so that the server knows who has Task Board.
            Server[i] ??= task ? new ShareLink() : new ShareLink(RequestMessage.Nothing(ServerTopics[i]));
            if (!Server[i].Due(state, now, task)) continue;
            Server[i].Sent(state);
            _serverNext = now + 1.5f;
            ServerLink.Send(state, Server[i]);
            return;
        }
    }

    // Once, to every teammate, for who has Task Board does not show beforehand. A ping is over too soon to try again.
    internal static void Broadcast(FactionHQ hq, string text)
    {
        if (!SteamLink.Ready) return;
        foreach (Player player in UnitRegistry.playerLookupSteamId.Values)
            if (IsTeammate(player, hq, true)) SteamLink.Send(player.SteamID, text);
    }

    // When each teammate was first heard from. What comes with that is how things stand already.
    private static readonly Dictionary<Player, float> Since = new();

    // A line on the HUD about a teammate, on servers where the mod posts none in team chat.
    internal static void Notice(Player from, string text)
    {
        if (!Plugin.HudMessages.Value || !ServerLink.PassesOn || string.IsNullOrEmpty(text)
            || !Since.TryGetValue(from, out float since) || Time.unscaledTime - since < 5f) return;
        AircraftActionsReport report = SceneSingleton<AircraftActionsReport>.i;
        if (report != null) report.ReportText($"{from.GetDisplayName(PlayerNameContext.Other).Replace('<', '(').Replace('>', ')')}: {text}", 6f);
    }

    internal static bool HasMod(Player player) => player != null && Known.Contains(player.SteamID);

    // `own` is the task you set, if any. `mine` is your aircraft's entry, or null while you have none.
    internal static void Tick(FactionHQ hq, SetTask own, FlightEntry mine)
    {
        if (GameManager.gameState != GameState.Multiplayer) return;
        try
        {
            Post(own);
            PostRequest();
            TellServer(own, mine);
            if (!SteamLink.Ready) return;
            if (!_listening)
            {
                _listening = true;
                SteamLink.Requested += id => Requests[id] = Time.unscaledTime;
                SteamLink.Failed += id =>
                {
                    if (Find(id) is { } player && Links.TryGetValue(player, out ShareLink[] links))
                        foreach (ShareLink link in links) link.Failed(Time.unscaledTime);
                };
            }
            Answer(hq);
            Receive(hq);
            // Coming to whoever asks for it shows only by whom you follow, so they have to know.
            bool answers = own?.Leader is Player asker && TaskRequests.All.Exists(r => r.Kind != RequestKind.Task && r.From == asker);
            States[0] = Plugin.ShareWithTaskBoard.Value || answers ? State(own, mine) : TaskMessage.Clear;
            foreach (RequestTopic topic in RequestMessage.Topics)
                States[1 + (int)topic] = TaskRequests.State(topic);
            Send(hq);
        }
        catch (Exception e)
        {
            if (!_warned) Plugin.Logger.LogWarning("Task sharing: " + e);
            _warned = true;
        }
    }

    private static readonly string CsarStart = TaskMessage.Set(FlightTask.Csar, 0f, 0f, null).Split('0')[0];
    private static readonly string[] States = new string[1 + RequestMessage.Topics.Length];

    private static ShareLink[] LinksTo(Player player)
    {
        if (Links.TryGetValue(player, out ShareLink[] links)) return links;
        links = new ShareLink[States.Length];
        links[0] = new ShareLink();
        foreach (RequestTopic topic in RequestMessage.Topics) links[1 + (int)topic] = new ShareLink(RequestMessage.Nothing(topic));
        return Links[player] = links;
    }

    // A server hears only what and where: not how far along you are, nor of a landing. That may be a delivery, and the next
    // take-off would be news again.
    private static string State(SetTask own, FlightEntry mine, bool server = false)
    {
        FlightPhase? phase = server ? null : mine?.Intent.Phase;
        // Down again after the mission. What the mission was no longer matters.
        if (own == null || phase == FlightPhase.Ground && own.Station.Flown) return TaskMessage.Clear;
        // By reference: once the leader has left there is no place to name instead.
        // Going on without a leader is nothing the player set, so it is no news for a server.
        if (own.Leader is null)
            return server && own.HasPosition ? TaskMessage.Clear : TaskMessage.Set(own.Task, own.Position.x, own.Position.z, phase);
        ulong id = own.Leader switch
        {
            Player player when player != null => player.SteamID,
            Aircraft aircraft when aircraft != null => aircraft.persistentID.Id,
            _ => 0
        };
        return id != 0 ? TaskMessage.Follow(own.Escort, id, phase) : TaskMessage.Clear;
    }

    private static Player Find(ulong id) =>
        UnitRegistry.playerLookupSteamId.TryGetValue(new CSteamID(id), out Player player) && player != null ? player : null;

    // Another player on your side whom you have not blocked or muted.
    // Whom you have only muted still gets what you share.
    internal static bool IsTeammate(Player player, FactionHQ hq, bool muted = false) =>
        player != null && player.SteamID != 0 && player.HQ == hq
        && (muted || !GameManager.MutedList.Contains(player)) && !GameManager.BlockList.Contains(player)
        && !(GameManager.GetLocalPlayer<Player>(out var me) && me == player);

    // Only teammates get through at all. Somebody still joining may turn into one, so requests wait a while.
    private static void Answer(FactionHQ hq)
    {
        Answered.Clear();
        foreach (var request in Requests)
        {
            bool teammate = IsTeammate(Find(request.Key), hq);
            if (teammate) SteamLink.Accept(request.Key);
            if (teammate || Time.unscaledTime - request.Value > RequestSeconds) Answered.Add(request.Key);
        }
        foreach (ulong id in Answered) Requests.Remove(id);
    }

    private static void Receive(FactionHQ hq)
    {
        Messages.Clear();
        SteamLink.Read(Messages);
        foreach (var (from, text) in Messages)
        {
            Player player = Find(from);
            if (player != null && (GameManager.MutedList.Contains(player) || GameManager.BlockList.Contains(player)))
            {
                // Else they would go on using up what is read in one go.
                SteamLink.Close(from);
                continue;
            }
            if (!IsTeammate(player, hq)) continue;
            if (text == TaskMessage.NoPing)
            {
                Pings.Active.Remove(player);
                continue;
            }
            bool asks = RequestMessage.TryParse(text, out RequestMessage request);
            TaskMessage message = default;
            if (!asks && !TaskMessage.TryParse(text, out message)) continue;
            Known.Add(from);
            if (!Since.ContainsKey(player)) Since[player] = Time.unscaledTime;
            foreach (ShareLink link in LinksTo(player)) link.Heard();
            if (!_linked && SteamLink.Relayed(from) is { } relayed)
            {
                _linked = true;
                Plugin.Logger.LogInfo($"Task sharing reached a teammate ({(relayed ? "through Steam's relays" : "DIRECTLY, which should not happen")}).");
            }
            if (asks) TaskRequests.Receive(player, request);
            else if (message.Ping is { } ping)
            {
                Pings.Add(player, ping, new GlobalPosition(message.X, 0f, message.Z), new PersistentID { Id = message.Unit });
                Notice(player, PingRules.Announcement(ping, PlaceNames.Describe(new GlobalPosition(message.X, 0f, message.Z), FlightTask.None)));
            }
            else if (message.Ends) FlightBoard.SetShared(player, null);
            else if (message.Leader == 0)
                Share(player, new SetTask(message.Task, new GlobalPosition(message.X, 0f, message.Z)), message);
            else if (message.LeaderAircraft is { } number)
            {
                if (UnitRegistry.TryGetUnit(new PersistentID { Id = number }, out Unit unit) && unit is Aircraft aircraft
                    && !aircraft.disabled && aircraft.Player == null && aircraft.NetworkHQ == hq)
                    Share(player, new SetTask(aircraft, message.Task == FlightTask.Escort), message);
            }
            else if (Find(message.Leader) is { } leader && leader != player && leader.HQ == hq)
                Share(player, new SetTask(leader, message.Task == FlightTask.Escort), message);
        }
    }

    private static void Share(Player player, SetTask task, in TaskMessage message)
    {
        task.Aircraft = player.Aircraft;
        task.Declared = message.Phase;
        // The same task again, for a new stage, is no news.
        if (!FlightBoard.IsShared(player, task))
        {
            string text = task.Leader is null ? FlightRules.Announcement(task.Task, PlaceNames.Describe(task.Position, task.Task))
                : task.Leader is Player leader ? (task.Escort ? "Escorting " : "Flying with ") + leader.GetDisplayName(PlayerNameContext.Other)
                : (task.Escort ? "Escorting " : "Flying with ") + "an AI aircraft";
            Notice(player, text);
        }
        FlightBoard.SetShared(player, task);
    }

    private static void Send(FactionHQ hq)
    {
        Gone.Clear();
        foreach (Player player in Links.Keys)
            if (!IsTeammate(player, hq, true)) Gone.Add(player);
        foreach (Player player in Gone) Links.Remove(player);
        foreach (Player player in UnitRegistry.playerLookupSteamId.Values)
        {
            if (!IsTeammate(player, hq, true)) continue;
            ShareLink[] links = LinksTo(player);
            for (int i = 0; i < links.Length; i++)
            {
                if (!links[i].Due(States[i], Time.unscaledTime, i == 0)) continue;
                // Versions before CSAR ignore it, and would go on showing the task before.
                if (i == 0 && States[i].StartsWith(CsarStart, StringComparison.Ordinal)) SteamLink.Send(player.SteamID, TaskMessage.Clear);
                if (SteamLink.Send(player.SteamID, States[i])) links[i].Sent(States[i]);
                else links[i].Failed(Time.unscaledTime);
            }
        }
    }
}
