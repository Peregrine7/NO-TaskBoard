using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace TaskBoard;

// The colours of the lines, icons and task names, one for each kind of task.
internal static class TaskColours
{
    internal sealed class Choice
    {
        internal string Label, Description;
        internal ConfigEntry<Color> Entry;
    }

    internal static readonly List<Choice> Choices = new();
    // Not a choice: a call for help should look like nothing else.
    internal static readonly Color Help = new(1f, 0.2f, 0.2f);
    private static ConfigEntry<Color> _ground, _air, _support, _transport, _recon, _escort, _rtb, _other;
    private static ConfigFile _config;

    internal static void Bind(ConfigFile config)
    {
        _config = config;
        _ground = Add("GroundAttack", "Ground Attack", new Color(1f, 0.4f, 0.33f), "Strike, SEAD, anti-ship and drone strike.");
        _air = Add("AirCombat", "Air Combat", new Color(1f, 0.62f, 0.15f), "Intercept, CAP and drone CAP.");
        _support = Add("Support", "Support", new Color(1f, 0.92f, 0.25f), "AWACS and missile defence.");
        _transport = Add("Transport", "Transport", new Color(0.4f, 0.6f, 1f), "Transports with cargo or troops, and CSAR.");
        _recon = Add("Recon", "Recon", new Color(0.8f, 0.7f, 1f), "Recon.");
        _escort = Add("Escort", "Escort", new Color(1f, 0.5f, 0.75f), "Lines to the aircraft that somebody has joined or is escorting.");
        _rtb = Add("Rtb", "RTB", new Color(0.5f, 1f, 0.55f), "Aircraft returning to base.");
        _other = Add("NoTask", "No Clear Task", new Color(0.75f, 0.78f, 0.76f), "Aircraft with no clear task.");
    }

    private static ConfigEntry<Color> Add(string key, string label, Color colour, string description)
    {
        ConfigEntry<Color> entry = _config.Bind("Colours", key, colour,
            description + " Also on the game's Accessibility settings page.");
        Choices.Add(new Choice { Label = label, Description = description, Entry = entry });
        return entry;
    }

    internal static Color Of(FlightTask task)
    {
        Color colour = (task switch
        {
            FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip or FlightTask.DroneStrike => _ground,
            FlightTask.Intercept or FlightTask.Cap or FlightTask.DroneCap => _air,
            FlightTask.MissileDefence or FlightTask.Awacs => _support,
            FlightTask.Escort => _escort,
            FlightTask.Recon => _recon,
            FlightTask.Transport or FlightTask.Csar => _transport,
            FlightTask.Rtb => _rtb,
            _ => _other
        }).Value;
        colour.a = 1f;
        return colour;
    }

    // Without writing the file, which would otherwise happen at every step of a slider being dragged.
    internal static void Set(ConfigEntry<Color> entry, Color colour)
    {
        bool save = _config.SaveOnConfigSet;
        _config.SaveOnConfigSet = false;
        try { entry.Value = colour; }
        finally { _config.SaveOnConfigSet = save; }
    }

    internal static void Save() => _config.Save();
}
