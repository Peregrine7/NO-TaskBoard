using System.Collections.Generic;
using NuclearOption.Chat;
using NuclearOption.MissionEditorScripts;
using NuclearOption.Networking;
using UnityEngine;

namespace TaskBoard;

// Something a player has pointed out to their side.
internal sealed class Ping
{
    internal PingType Type;
    internal PersistentID Unit;     // what it is on, if anything
    internal string Pilot;          // null for your own
    internal float Ends, Until;     // at the latest, and as things stand
    internal Marker Marker;
    internal bool Lost;             // your side no longer sees the unit: the marker is where it was last seen
}

// Pings: a place or unit picked on the map, or the selected target. They go to
// teammates with Task Board, as tasks do. Everybody else gets a line of team chat, or is told by the server.
internal static class Pings
{
    private const float LineEvery = 10f;    // the game allows five lines of chat in 30 s, and the player may want some
    internal static readonly Dictionary<Player, Ping> Active = new();
    private static readonly List<Player> Over = new();
    private static readonly List<float> Made = new();      // the times of the last minute
    private static float _next, _nextLine;

    internal static bool Possible => GameManager.gameState == GameState.Multiplayer && GameManager.GetLocalHQ(out _);

    // In the game's flight controls.
    internal static int? TargetAction, MenuAction;

    // The keys, every frame.
    internal static void ReadKeys()
    {
        if (!Plugin.TaskScreen.Value || InputFieldChecker.InsideInputField || CursorManager.GetFlag(CursorFlags.Chat | CursorFlags.GameMenu)) return;
        if (MenuPressed()) TaskPicker.OpenAtCursor();
        if (!Possible || !GameManager.GetLocalAircraft(out Aircraft aircraft) || aircraft.disabled) return;
        if (TargetAction is { } action && GameManager.playerInput != null && GameManager.playerInput.GetButtonDown(action)) Target(aircraft);
    }

    // The game does not take a default for a button it uses itself, so the middle one is it for as long as nothing is bound.
    private static bool MenuPressed() =>
        MenuAction is { } action && GameManager.playerInput?.controllers.maps.GetFirstElementMapWithAction(action, false) != null
            ? GameManager.playerInput.GetButtonDown(action) : Input.GetMouseButtonDown(2);

    // The first selected target your side has a position for, at that position.
    private static void Target(Aircraft aircraft)
    {
        FactionHQ hq = aircraft.NetworkHQ;
        if (hq == null || aircraft.weaponManager == null) return;
        foreach (Unit unit in aircraft.weaponManager.GetTargetList())
        {
            if (unit == null || unit.disabled || !hq.TryGetKnownPosition(unit, out GlobalPosition position)) continue;
            Make(unit.NetworkHQ != null && unit.NetworkHQ != hq ? PingType.Enemy : PingType.Ping, position, unit);
            return;
        }
        ServerLink.Tell("Select a target to ping it.");
    }

    internal static void Make(PingType type, GlobalPosition position, Unit follow = null)
    {
        if (!Possible || !GameManager.GetLocalPlayer<Player>(out var me) || me.HQ == null) return;
        float now = Time.unscaledTime;
        if (now < _next)
        {
            ServerLink.Tell($"You can ping again in {Mathf.CeilToInt(_next - now)} s.");
            return;
        }
        // As many as a server passes on, and a little over a minute, so that the two never disagree.
        Made.RemoveAll(at => now - at > 61f);
        if (Made.Count >= PingRules.AMinute)
        {
            ServerLink.Tell($"{PingRules.AMinute} pings a minute at most.");
            return;
        }
        Made.Add(now);
        _next = now + PingRules.Between;
        PersistentID unit = follow != null ? follow.persistentID : PersistentID.None;
        string line = TaskMessage.SetPing(type, position.x, position.z, unit.Id);
        Add(me, type, position, unit);
        TaskSharing.Broadcast(me.HQ, line);
        if (!ServerLink.TellsTeam) Post(type, position, now);
        if (ServerLink.Wanted) ServerLink.Send(line);
    }

    internal static bool HasOwn => GameManager.GetLocalPlayer<Player>(out var me) && Active.ContainsKey(me);

    // Takes your ping back, for everybody.
    internal static void Cancel()
    {
        if (!GameManager.GetLocalPlayer<Player>(out var me) || !Active.Remove(me) || me.HQ == null) return;
        TaskSharing.Broadcast(me.HQ, TaskMessage.NoPing);
        if (ServerLink.Wanted) ServerLink.Send(TaskMessage.NoPing);
    }

    private static void Post(PingType type, GlobalPosition position, float now)
    {
        if (now < _nextLine || !Plugin.ShareTask.Value || !PlayerSettings.chatEnabled || NetworkSceneSingleton<ChatManager>.i == null) return;
        Where where = PlaceNames.Describe(position, FlightTask.None);
        string text = PingRules.Announcement(type, where);
        if (where.Grid.Length == 0 || !ChatManager.CanSend(text, false, false)) return;
        _nextLine = now + LineEvery;
        ChatManager.SendChatMessage(text, false);
    }

    // One each: a new one replaces the last.
    internal static void Add(Player player, PingType type, GlobalPosition position, PersistentID unit)
    {
        string pilot = GameManager.GetLocalPlayer<Player>(out var me) && me == player ? null : player.GetDisplayName(PlayerNameContext.Other);
        float ends = Time.unscaledTime + (unit.IsValid ? PingRules.LastsOnUnit : PingRules.Lasts);
        Active[player] = new Ping
        {
            Type = type, Unit = unit, Pilot = pilot, Ends = ends, Until = ends,
            Marker = Markers.For(PingRules.Name(type), pilot, type, Markers.OnGround(position))
        };
    }

    // Every frame.
    internal static void Tick()
    {
        if (Active.Count == 0) return;
        FactionHQ hq = SceneSingleton<DynamicMap>.i == null ? null : SceneSingleton<DynamicMap>.i.HQ;
        Over.Clear();
        foreach (var ping in Active)
            if (hq == null || ping.Key == null || ping.Key.HQ != hq || ping.Value.Pilot != null && !TaskSharing.IsTeammate(ping.Key, hq) || Time.unscaledTime >= ping.Value.Until || !Follow(ping.Value, hq))
                Over.Add(ping.Key);
        foreach (Player player in Over) Active.Remove(player);
    }

    // Kept on its unit for as long as your own side sees it, then left where it was last seen. False once there is
    // nothing left to point at.
    private static bool Follow(Ping ping, FactionHQ hq)
    {
        if (ping.Unit.NotValid) return true;
        if (!UnitRegistry.TryGetUnit(ping.Unit, out Unit unit) || unit == null || unit.disabled) return ping.Lost;
        bool known = hq.TryGetKnownPosition(unit, out GlobalPosition position);
        if (known) ping.Marker.Position = position;
        bool lost = !known || unit.NetworkHQ != hq && !hq.trackingDatabase[unit.persistentID].Observed();
        if (lost != ping.Lost)
        {
            ping.Lost = lost;
            ping.Until = PingRules.Until(lost, Time.unscaledTime, ping.Ends, ping.Until);
            ping.Marker = Markers.For(PingRules.Name(ping.Type) + (lost ? " (last seen)" : ""), ping.Pilot, ping.Type, ping.Marker.Position);
        }
        ping.Marker.On = unit;
        return true;
    }
}
