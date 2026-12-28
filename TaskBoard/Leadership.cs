using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace TaskBoard;

// Who leads a mission that several players have joined: the first of them, until they hand it over, leave, land or are lost.
// Then it is the next who joined. Each game only ever moves its own player; the leader's says who comes after them, so
// that everybody picks the same one.
internal static class Leadership
{
    // To hear from the new leader. A mission its leader has dropped is remembered for as long.
    private const float HandoverSeconds = 10f;
    // Two who take the same request at once cannot know of each other yet.
    private const float TieSeconds = 15f;

    private static readonly Dictionary<Player, ulong[]> Heirs = new();
    private static readonly Dictionary<Player, ulong> Leads = new();
    private static readonly JoinOrder Order = new();
    private static readonly List<ulong> Joined = new();
    // Whom you are giving the lead to, and whether you stay on under them.
    private static Player _to;
    private static float _since;
    private static bool _stay, _done;

    internal static void Reset()
    {
        Heirs.Clear();
        Leads.Clear();
        Joined.Clear();
        Order.Seed(Joined, 0);
        _to = null;
    }

    internal static void Receive(Player from, in RequestMessage message)
    {
        if (message.Topic == RequestTopic.Heirs)
        {
            if (message.Players == null) Heirs.Remove(from);
            else Heirs[from] = message.Players;
        }
        else if (message.Owner == 0) Leads.Remove(from);
        else
        {
            Leads[from] = message.Owner;
            FlightBoard.Hurry();
        }
    }

    internal static string State(RequestTopic topic) =>
        topic == RequestTopic.Heirs ? RequestMessage.Heirs(Order.Present())
        : _to != null ? RequestMessage.Lead(_to.SteamID) : RequestMessage.Nothing(topic);

    private static bool IsFlying(Player player) => player != null && player.Aircraft != null && !player.Aircraft.disabled;

    private static string Name(Player player) => player.GetDisplayName(PlayerNameContext.Other);

    // The leader of the mission this player is on, who may be themself. Whoever asks for wingmen of their own gets them.
    internal static Player Root(Player player)
    {
        for (int i = 0; i < 16; i++)
        {
            if (TaskRequests.WantsCompany(player) || FlightBoard.LeaderOf(player) is not { } above || !IsFlying(above)) break;
            player = above;
        }
        return player;
    }

    internal static bool CanGive(FlightEntry entry) =>
        entry.Human && entry.Shared && !entry.Escort && !entry.Covers && entry.Leader is { Mine: true } && FlightBoard.CanSetOwn && FlightBoard.OwnTask?.Leader is null;

    internal static void Give(Player to, bool stay = true)
    {
        _to = to;
        _stay = stay;
        _done = false;
        _since = Time.unscaledTime;
        FlightBoard.Hurry();
    }

    // You are leaving your mission: to the first who joined it.
    internal static void Leave()
    {
        foreach (ulong id in Order.Present())
            if (TaskSharing.Find(id) is { } next && IsFlying(next))
            {
                Give(next, false);
                return;
            }
    }

    // Before the list of aircraft is made.
    internal static void Tick(FactionHQ hq)
    {
        TaskRequests.Forget(Heirs, hq);
        TaskRequests.Forget(Leads, hq);
        if (!GameManager.GetLocalPlayer<Player>(out var me)) return;
        Joined.Clear();
        FlightBoard.CollectJoined(me, Joined);
        Order.Update(Joined);
        KeepLeader(hq, me);
        HandOver(me);
    }

    private static void KeepLeader(FactionHQ hq, Player me)
    {
        if (FlightBoard.OwnTask is not { Escort: false } own) return;
        if (own.Leader is null)
        {
            if (own.Request is { } request && own.Joined > 0f && Time.unscaledTime - own.Joined < TieSeconds && Joined.Count == 0
                && TaskRequests.FirstOn(request) is { } other && FlightBoard.LeaderOf(other) == null && other.SteamID < me.SteamID && FlightBoard.CanFollow(other))
            {
                own.Target = null;
                own.Leader = other;
            }
            return;
        }
        // The AI's own aircraft can be joined too, but there is nobody to take it over from.
        if (own.Leader is not Player leader) return;
        if (IsFlying(leader) && leader.HQ == hq && !(own.LeaderFlew && IsAtBase(leader, hq)))
        {
            if (Heirs.TryGetValue(leader, out ulong[] heirs)) own.Heirs = heirs;
            if (FlightBoard.MissionOf(leader) is { } mission)
            {
                own.Mission = mission;
                own.MissionSeen = Time.unscaledTime;
            }
            else if (Time.unscaledTime - own.MissionSeen > HandoverSeconds) own.Mission = null;
            // Not at once when they stop: they may have been shot down, and this game not know it yet.
            if (TaskRequests.RequestOf(leader) is { } on) own.Request = on;
            else if (own.Mission == null || FlightBoard.MissionOf(leader) != null) own.Request = null;

            if (Leads.TryGetValue(leader, out ulong given))
            {
                if (given == me.SteamID) TakeOver(own, me);
                else if (TaskSharing.Find(given) is { } next && next != leader && IsFlying(next) && FlightBoard.CanFollow(next)) Switch(own, next);
            }
            // They have joined somebody in turn. Not while that one is giving them the lead.
            else if (!TaskRequests.WantsCompany(leader) && FlightBoard.LeaderOf(leader) is { } above && above != me && IsFlying(above) && !IsAtBase(above, hq)
                && !(Leads.TryGetValue(above, out ulong to) && to == leader.SteamID) && FlightBoard.CanFollow(above)) Switch(own, above);
            return;
        }
        if (own.Heirs == null) return;
        foreach (ulong heir in own.Heirs)
        {
            if (heir == me.SteamID)
            {
                TakeOver(own, me);
                return;
            }
            if (TaskSharing.Find(heir) is not { } next || next.HQ != hq || !IsFlying(next)) continue;
            Switch(own, next);
            HelpKey.Say($"{Name(next)} leads the mission now");
            return;
        }
    }

    // Not a leader who has yet to take off: only LeaderFlew tells those apart.
    private static bool IsAtBase(Player player, FactionHQ hq) =>
        player.Aircraft.radarAlt < 1f && hq.AnyNearAirbase(player.Aircraft.transform.position, out _);

    private static void Switch(SetTask own, Player leader)
    {
        own.Leader = leader;
        own.LeaderFlew = false;
    }

    // The mission becomes yours, as its leader had set it or, if they had not, as far as could be told.
    private static void TakeOver(SetTask own, Player me)
    {
        _to = null;
        Order.Seed(own.Heirs ?? new ulong[0], me.SteamID);
        SetTask mission = own.Mission;
        FlightTask task = mission != null ? FlightRules.ForWingman(mission.Task) : own.HasPosition ? own.Task : FlightTask.None;
        bool known = System.Array.IndexOf(FlightRules.Settable, task) >= 0;
        FlightBoard.TakeOver(!known ? null : new SetTask(task, mission?.Position ?? own.Position)
        {
            Request = own.Request, Next = own.Next, Delivery = own.Delivery, Station = own.Station, Aircraft = own.Aircraft,
            Target = mission?.Target is { Gone: false } target ? UnitTarget.For(target.Unit, task, me.HQ) : null
        });
        HelpKey.Say(known ? $"You lead the mission now: {FlightRules.Name(task)}" : "You lead the mission now");
    }

    // You go under the new leader only once they lead, or you would be following each other.
    private static void HandOver(Player me)
    {
        if (_to is null) return;
        if (!IsFlying(_to))
        {
            _to = null;
            return;
        }
        if (!_done && FlightBoard.MissionOf(_to) != null)
        {
            _done = true;
            if (_stay && FlightBoard.CanSetOwn && FlightBoard.OwnTask?.Leader is null)
            {
                TaskRequests.StopAskingForCompany();
                FlightBoard.Follow(_to, false, FlightBoard.OwnRequest, quiet: true);
            }
            HelpKey.Say($"{Name(_to)} leads the mission now");
        }
        if (Time.unscaledTime - _since <= HandoverSeconds) return;
        if (!_done) HelpKey.Say($"{Name(_to)} could not take the lead");
        _to = null;
    }
}
