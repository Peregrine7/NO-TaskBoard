using System;

namespace TaskBoard;

internal enum PingType { Ping, Enemy, Defend }

// What pings and markers need that does not come from the game.
internal static class PingRules
{
    // How long a ping stays: at a place; on a unit your side sees; where one was last seen.
    internal const float Lasts = 60f, LastsOnUnit = 300f, LastsUnseen = 90f;
    // A server may allow one every five seconds, and the way there is not always as long.
    internal const float Between = 5.5f;
    internal const int AMinute = 6;

    // When it ends, once its unit is lost from sight or seen again. Coming and going does not keep it alive for ever.
    internal static float Until(bool lost, float now, float ends, float until) =>
        lost ? Math.Min(now, ends) + LastsUnseen : Math.Max(ends, until);
    internal static readonly PingType[] Types = { PingType.Ping, PingType.Enemy, PingType.Defend };

    internal static string Name(PingType type) => type switch
    {
        PingType.Enemy => "ENEMY",
        PingType.Defend => "DEFEND",
        _ => "PING"
    };

    // For teammates without the mod.
    internal static string Announcement(PingType type, in Where where)
    {
        string place = where.Name == null ? where.Grid : $"{(where.Side == null ? "" : where.Side + " of ")}{where.Name} {where.Grid}";
        string at = where.Side == null ? "at " : "";
        return type switch
        {
            PingType.Enemy => $"Enemy {at}{place}",
            PingType.Defend => "Defend " + place,
            _ => $"Look {at}{place}"
        };
    }

    // What a marker says. A pilot's name must not add formatting, nor be taken for the HUD's own {0}.
    internal static string Label(string what, string pilot, string colour) =>
        $"<color=#{colour}>{what}</color>" + (string.IsNullOrEmpty(pilot) ? "" : " " + pilot
            .Replace('<', '(').Replace('>', ')').Replace('{', '(').Replace('}', ')'));
}
