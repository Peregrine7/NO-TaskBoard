using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Chat;
using NuclearOption.Networking;
using Steamworks;
using UnityEngine;

namespace TaskBoard;

// Shares the task you set through team chat, which works on any server. Off until you turn it on,
// because the messages are posted under your name. Tasks teammates share are always read.
internal static class TaskSharing
{
    private static ShareSchedule _schedule = new();

    internal static void Reset() => _schedule = new ShareSchedule();

    // `own` is the task you set, if any, and `landed` says your last one ended with a landing.
    // `mine` is your aircraft's entry, or null while you have none.
    internal static void Tick(SetTask own, bool landed, FlightEntry mine)
    {
        if (GameManager.gameState != GameState.Multiplayer || !PlayerSettings.chatEnabled) return;
        ChatManager chat = NetworkSceneSingleton<ChatManager>.i;
        if (chat == null) return;

        string state = "";
        FlightPhase? phase = mine?.Intent.Phase;
        bool told = _schedule.LastSent == TaskMessage.Landed;
        if (Plugin.ShareTask.Value && (landed && _schedule.LastSent.Length > 0
            || own != null && phase == FlightPhase.Ground && own.Station.Flown)) state = TaskMessage.Landed;
        else if (Plugin.ShareTask.Value && own != null)
        {
            if (mine == null && told) return;
            // By reference: once the leader has left there is no place to name instead.
            if (own.Leader is not null)
            {
                if (own.Leader != null && own.Leader.SteamID != 0) state = TaskMessage.FollowState(own.Escort, own.Leader.SteamID, phase);
            }
            else
            {
                string grid = SceneSingleton<DynamicMap>.i.gridLabels.GetGridPosition(own.Position);
                if (!string.IsNullOrEmpty(grid)) state = TaskMessage.State(own.Task, grid, phase);
            }
            // Losing your aircraft is not news about the task: say nothing until you are in the next one.
            if (state.Length > 0 && mine == null && _schedule.LastSent.StartsWith(state)) return;
        }
        // Teammates already dropped the task when you landed, so there is nothing to clear.
        if (state.Length == 0 && told) return;
        float now = Time.timeSinceLevelLoad;
        // Give the aircraft time to pick up speed after take-off, or the ETA would be nonsense.
        float settle = phase == FlightPhase.EnRoute
            && (told || _schedule.LastSent.EndsWith(FlightRules.Name(FlightPhase.Ground))) ? 20f : 3f;
        if (!_schedule.Due(state, settle, now)) return;
        string message = state.Length == 0 ? TaskMessage.Clear
            : phase == FlightPhase.EnRoute && state != TaskMessage.Landed ? TaskMessage.WithEta(state, mine.EtaMinutes) : state;
        // Counts the player's own messages as well; when the limit is reached this waits its turn.
        if (!ChatManager.CanSend(message, false, false)) return;
        ChatManager.SendChatMessage(message, false);
        _schedule.Sent(state, now);
    }

    internal static void Receive(string message, Player player, bool allChat)
    {
        DynamicMap map = SceneSingleton<DynamicMap>.i;
        if (!Plugin.TaskScreen.Value || allChat || player == null || map == null || map.HQ == null
            || player.HQ != map.HQ || GameManager.MutedList.Contains(player) || GameManager.BlockList.Contains(player)
            || GameManager.GetLocalPlayer<Player>(out var me) && me == player) return;
        if (TaskMessage.Ends(message))
        {
            FlightBoard.SetShared(player, null);
            return;
        }
        if (TaskMessage.TryParseFollow(message, out bool escort, out ulong id, out FlightPhase? stage))
        {
            if (UnitRegistry.playerLookupSteamId.TryGetValue(new CSteamID(id), out Player leader)
                && leader != null && leader != player && leader.HQ == player.HQ)
                FlightBoard.SetShared(player, new SetTask(leader, escort) { Aircraft = player.Aircraft, Declared = stage });
            return;
        }
        if (!TaskMessage.TryParse(message, out FlightTask task, out string grid, out FlightPhase? phase)) return;
        Traverse labels = Traverse.Create(map.gridLabels);
        var (x, z) = TaskMessage.GridCentre(grid, labels.Field("offsetX").GetValue<int>(), labels.Field("offsetY").GetValue<int>());
        var position = new GlobalPosition(x, 0f, z);
        // A square that is not on this map.
        if (map.gridLabels.GetGridPosition(position) != grid) return;
        FlightBoard.SetShared(player, new SetTask(task, position) { Aircraft = player.Aircraft, Declared = phase });
    }
}

[HarmonyPatch]
internal static class TaskChatPatch
{
    // Mirage generates the name with a numeric suffix.
    private static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(ChatManager)).Where(m =>
        m.Name.StartsWith("UserCode_TargetReceiveMessage") && m.GetParameters() is { Length: 4 } p
        && p[1].ParameterType == typeof(string) && p[2].ParameterType == typeof(Player) && p[3].ParameterType == typeof(bool));

    private static bool Prepare() => TargetMethods().Any();

    // The text as sent, before the game filters it for display.
    private static void Prefix(string __1, Player __2, bool __3)
    {
        try { TaskSharing.Receive(__1, __2, __3); }
        catch (System.Exception e) { Plugin.Logger.LogWarning("Shared task ignored: " + e.Message); }
    }
}
