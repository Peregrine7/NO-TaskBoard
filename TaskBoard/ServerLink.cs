using System;
using Cysharp.Threading.Tasks;
using NuclearOption.Chat;
using NuclearOption.ModdingApi;
using UnityEngine;

namespace TaskBoard;

// A server can pass tasks and pings on to players without Task Board. One that does has a chat command for it, and
// the game tells every player which commands a server has. It gets the same lines as teammates do, as that command,
// so none of it shows in chat.
internal static class ServerLink
{
    private const string Command = "mark";
    private static bool _warned;
    private static string _refused;

    internal static bool PassesOn => Description != null;
    // It says so in the command's description when it writes to the team itself. Otherwise that is up to each player.
    internal static bool TellsTeam => Description is { } said && said.Contains("tells your team");

    // And so when it has tasks of its own to suggest.
    internal static bool HasTasks => Description is { } said && said.Contains("has tasks to join");

    // Not what a player with TEAM CHAT off does, if the server would write it to the team.
    internal static bool Wanted => PassesOn && (Plugin.ShareTask.Value || !TellsTeam);

    private static string Description
    {
        get
        {
            ChatCommandManager commands = NetworkSceneSingleton<ChatCommandManager>.i;
            // Another server may have a command of that name for something else.
            return commands != null && commands.TryGetModServerCommandDescriptor(Command, out ChatCommandDescriptor found)
                && found.Description != null && found.Description.Contains("Task Board") ? found.Description : null;
        }
    }

    // With a link, what was not taken is tried again later, for as long as it is still so.
    internal static void Send(string line, ShareLink link = null) => SendAsync(line, link).Forget();

    private static async UniTaskVoid SendAsync(string line, ShareLink link)
    {
        ChatCommandResult? answer = await Run(line);
        if (answer is { Success: true }) return;
        // The same refusal of something tried again is said only once.
        if (answer is { } refused && (link == null || refused.Message != _refused)) Tell(_refused = refused.Message);
        link?.Failed(Time.unscaledTime);
    }

    // What the server has to say to this line, or null.
    internal static async UniTask<string> Ask(string line) => await Run(line) is { Success: true } answer ? answer.Message : null;

    private static async UniTask<ChatCommandResult?> Run(string line)
    {
        try
        {
            return await NetworkSceneSingleton<ChatCommandManager>.i.CmdExecuteCommand(Command, line);
        }
        catch (Exception e)
        {
            if (!_warned) Plugin.Logger.LogWarning("Telling the server: " + e.Message);
            _warned = true;
            return null;
        }
    }

    // A line on this player's own screen only.
    internal static void Tell(string text)
    {
        if (!string.IsNullOrEmpty(text) && SceneSingleton<GameplayUI>.i != null) SceneSingleton<GameplayUI>.i.GameMessage(text);
    }
}
