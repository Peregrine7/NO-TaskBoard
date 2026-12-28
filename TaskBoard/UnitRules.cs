using System;

namespace TaskBoard;

// What was clicked on the map, as far as it decides which tasks make sense and which others are like it.
internal enum UnitSort { None, Aircraft, Missile, Nuke, Ship, Radar, Vehicle, Building, OwnShip, Pilot }

internal static class UnitRules
{
    private static readonly FlightTask[] Nothing = { },
        OnAircraft = { FlightTask.Intercept },
        OnMissile = { FlightTask.Intercept, FlightTask.MissileDefence },
        OnShip = { FlightTask.AntiShip, FlightTask.DroneStrike, FlightTask.Recon },
        OnRadar = { FlightTask.Sead, FlightTask.Strike, FlightTask.DroneStrike, FlightTask.Recon },
        OnGround = { FlightTask.Strike, FlightTask.DroneStrike, FlightTask.Recon },
        ForPilot = { FlightTask.Csar },
        WithOwnShip = { FlightTask.Cap, FlightTask.DroneCap, FlightTask.Awacs, FlightTask.MissileDefence, FlightTask.Transport };

    // SEAD is for these as well as for radars. By the game's own ratings SAMs, AAA and their launchers are at 0.5 or more
    // against aircraft, while tanks and IFVs with a gun that reaches them stay below, or are better against the ground.
    internal static bool IsAirDefence(float antiAir, float antiSurface) => antiAir >= 0.5f && antiAir > antiSurface;

    // In the order of the menu.
    internal static FlightTask[] Tasks(UnitSort sort) => sort switch
    {
        UnitSort.Aircraft => OnAircraft,
        UnitSort.Missile or UnitSort.Nuke => OnMissile,
        UnitSort.Ship => OnShip,
        UnitSort.Radar => OnRadar,
        UnitSort.Vehicle or UnitSort.Building => OnGround,
        UnitSort.OwnShip => WithOwnShip,
        UnitSort.Pilot => ForPilot,
        _ => Nothing
    };

    internal static bool Fits(FlightTask task, UnitSort sort) => Array.IndexOf(Tasks(sort), task) >= 0;

    // Once the first is destroyed, the task moves on to one like it that is no further from there than this. Air defences
    // stay with the site they protect, unless its pilot has `selected` the next one.
    internal static float Nearby(UnitSort sort, bool selected = false) => sort switch
    {
        UnitSort.Missile or UnitSort.Nuke => 30000f,
        // Any further and an intercept would go from one to the next across the whole map.
        UnitSort.Aircraft => selected ? 20000f : 8000f,
        UnitSort.Ship => 20000f,
        UnitSort.Radar => selected ? 10000f : 3000f,
        UnitSort.Vehicle or UnitSort.Building => 5000f,
        _ => 0f
    };

    // How well another unit takes its place, lower is better; none if it does not. The same type comes first. One
    // nuclear missile is as bad as the next, whatever type it is, but other missiles have little in common.
    internal static float? Score(UnitSort sort, UnitSort other, bool sameType, float distance, bool selected = false)
    {
        if (sort != other || distance > Nearby(sort, selected) || sort == UnitSort.Missile && !sameType) return null;
        return sameType ? distance : distance + Nearby(sort);
    }

    // Goes on looking for this long: the next missile of a salvo may only just have been seen.
    internal const float LookSeconds = 10f;

    // These stay where they are, near enough: going from one to the next must not lead on to another objective.
    internal static bool IsOnGround(UnitSort sort) => sort is UnitSort.Radar or UnitSort.Vehicle or UnitSort.Building;

    // How far a moving unit gets before teammates are told of its place again. Their Task Board follows the unit itself;
    // the place is for versions that cannot.
    internal const float TellAgain = 2000f;

    // For teammates without the mod: "Intercepting enemy Piledriver near Fd42".
    internal static string Announcement(FlightTask task, string unit, in Where where) => task switch
    {
        FlightTask.Strike => "Flying a strike on",
        FlightTask.Sead => "Going after",
        FlightTask.AntiShip => "Attacking",
        FlightTask.DroneStrike => "Flying a drone strike on",
        FlightTask.Intercept => "Intercepting",
        FlightTask.MissileDefence => "Flying missile defence against",
        FlightTask.Recon => "Scouting",
        _ => null
    } is { } doing ? $"{doing} enemy {unit}{RequestRules.Place(where, " near ")}" : null;

    internal static string AskLine(FlightTask task, string unit, in Where where, int players) => task switch
    {
        FlightTask.Strike => "a strike on",
        FlightTask.Sead => "SEAD on",
        FlightTask.AntiShip => "a ship strike on",
        FlightTask.DroneStrike => "a drone strike on",
        FlightTask.Intercept => "an intercept of",
        FlightTask.MissileDefence => "missile defence against",
        FlightTask.Recon => "recon of",
        _ => null
    } is { } what ? $"Requesting {what} enemy {unit}{RequestRules.Place(where, " near ")}{RequestRules.Already(players)}" : null;

    // Whose place is up there with you rather than on the ground.
    internal static bool InAir(FlightTask task) =>
        task is FlightTask.Intercept or FlightTask.Cap or FlightTask.DroneCap or FlightTask.Awacs or FlightTask.MissileDefence;

    // How much of the marker over a place to show, so that it is not in the way of what is there while you look straight at
    // it: none near the middle of the view, all of it a little further out. As a share of the screen's height, so that
    // zooming in clears more room around it.
    internal static float MarkerStrength(float fromMiddle) => Math.Max(0f, Math.Min(1f, (fromMiddle - 0.06f) / 0.05f));

    // Where to turn the head from straight ahead, in degrees right and down, as far as the game's own padlock goes.
    // From how far the thing is to the right, above and ahead.
    internal static (float pan, float tilt) Look(float right, float up, float ahead)
    {
        const double degrees = 180d / Math.PI;
        double flat = Math.Sqrt(right * right + ahead * ahead);
        if (flat < 1e-6 && Math.Abs(up) < 1e-6) return (0f, 0f);
        double pan = Math.Atan2(right, ahead) * degrees, tilt = -Math.Atan2(up, flat) * degrees;
        return ((float)Math.Max(-165d, Math.Min(165d, pan)), (float)Math.Max(-65d, Math.Min(45d, tilt)));
    }
}
