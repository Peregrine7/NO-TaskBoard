# What a server can do for Task Board

Everything here is optional. On a server that does none of it, Task Board shares tasks and pings from game to game and posts a line of team chat.

## The command

The server registers a chat command called `mark` with one text argument. **Its description must contain `Task Board`**; the mod takes any other
`mark` for somebody else's command. The mod calls it in the background, so nothing of it shows in chat. An empty answer means done. A refusal's text
is shown to that player.

If the server writes to the team itself, the description also has the words `tells your team`. The mod then posts no lines of team chat, and with the
player's TEAM CHAT button off, the server is told nothing of what they do. Without those words the mod posts its lines for players who have TEAM CHAT
on, and tells the server either way, such as for markers.

Every player with Task Board sends a `TB1 CLEAR` soon after joining, so a server knows who has it.

## The lines

| Line | Meaning |
|---|---|
| `TB1 SET <Task> <x> <z> -` | The player set this task, at this place in metres |
| `TB1 JOIN <id> -`, `TB1 ESCORT <id> -` | They fly with a player (Steam ID) or an AI aircraft (the game's unit number, below 4294967296) |
| `TB1 CLEAR` | They have no task any more |
| `TB1 PING <Ping, Enemy or Defend> <x> <z> <unit or ->` | They pinged a place or a unit |
| `TB1 HELP <n>` | They call for help, wherever their aircraft is |
| `TB1 WITH <n> <Join or Escort>` | They ask others to join or escort them |
| `TB1 ASK <n> <Task> <x> <z>` | They ask for this task to be done at this place. Of several requests, the server hears the oldest |
| `TB1 PING -`, `TB1 HELP -`, `TB1 WITH -`, `TB1 ASK -` | That is over |

Tasks: `Strike` `Sead` `AntiShip` `DroneStrike` `Intercept` `Cap` `DroneCap` `Awacs` `MissileDefence` `Recon` `Transport` `Csar`. `<n>` tells one request from the next by the same player. The last word of a task
line may also be a stage. Later versions may add words, so ignore what you do not know.

Check that a unit is known to the player's side before saying anything about it.

## Tasks of its own

A server can suggest tasks to each side. They appear among the requests on the TASK LIST page, and any number of players can join one. If it does, the
command's description also has the words `has tasks to join`, and the mod asks for the list every five seconds.

| Line | Answer |
|---|---|
| `TB1 LIST <revision>` | `TB1 SAME` if that is still the latest, else `TB1 LIST <revision>` and a line for each task: `<n>\|<Task>\|<x>\|<z>\|<unit or ->\|<text>` |
| `TB1 ON 1 <n>`, `TB1 ON -` | Nothing. The player has joined the server's task `<n>`, or is on none of them any more |

The whole answer has to stay under 1300 bytes. `<n>` is never used again in the same mission. With a unit, the task follows it for as long as the
player's side knows where it is. The text is a few words on what is there, 40 characters at most. A task that is no longer listed is over, for
those on it too. Never list what the player's side does not know.

Task Boards tell each other who has joined what, so the server's answer does not have to say.

A server that shows pings as mission objectives begins their unique names with `TB_PING_`. Task Board then does not take them for part of the mission.

## With and without NukeStats on the server

Task Board needs nothing on the server. A server that also runs the NukeStats plugin, with `Enabled` on in the settings below, adds this for players who do **not** have the mod:

| | Any server | A server with NukeStats |
|---|---|---|
| Tasks, calls for help, requests and pings between players with the mod | Yes | Yes |
| Tasks from the server, which players with the mod can join | No | Yes, if the owner turns them on |
| What players without the mod get | A line of team chat, from pilots who have TEAM CHAT on | The same, and server messages or markers if the owner turns them on |
| Can they switch it off? | Only by muting that player or turning chat off | Server messages and markers: yes, with `/menu pings\|off` and `/menu markers\|off` |
| Pinging a target without the mod | No | Yes: lock it, unlock it and lock it again within 3 seconds |

The owner has a switch for each part, in the `[Pings]` section of the NukeStats settings:

| Setting | Default | What it does |
|---|---|---|
| `Enabled` | `false` | The whole link with Task Board. Off, the mod posts its lines of team chat as on any other server. |
| `Messages` | `false` | Server messages, in place of the team chat lines of pilots with the mod. |
| `TaskMessages`, `RequestMessages`, `HelpMessages`, `PingMessages` | `true` | Which of them are told. |
| `Markers` | `false` | The game's own markers for players without the mod. |
| `EnemyMarkers`, `HelpMarkers` | `true` | Which markers: on a pinged enemy, and on a pilot who calls for help. |
| `MessagesDefault`, `MarkersDefault` | `true` | What players get who have not chosen for themselves. |
| `DoubleLock` | `true` | Pinging a target by locking it twice. |

This is part of the public [NukeStats](https://github.com/Tomosnuclearbombos/nuclear-option-toolkit/releases/latest) from version 3.2.0, and is off until you turn it on. To have it on your server, set `Enabled` to `true` in the `[Pings]` section of the NukeStats settings. For tasks from the server, also set `Enabled` to `true` in the `[Requests]` section.
