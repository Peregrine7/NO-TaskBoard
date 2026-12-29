# Task Board

**See what every friendly aircraft is up to, and where it is going.**

A Nuclear Option mod that adds a **TASK** screen to the full-screen map. See your team's tasks and routes, set your own task,
ask for help, and join or escort other aircraft. Only you need it installed, not the server or other players.

<img src="docs/images/tasks-page.jpg" width="262" alt="The TASK LIST page: a CAP request with the player who joined it underneath, then player tasks grouped by kind and place, and a helicopter on its way to a downed pilot marked CSAR">

> **AI-created:** most of the code and documentation was written by AI (Claude Opus 5.6), with some code from UI Plus
> ([credits](#credits)) and HUD Declutter. Ideas, direction, footage and in-game testing are human.

## Install

Needs [BepInEx 5](https://github.com/BepInEx/BepInEx/releases). Built for Nuclear Option 0.35.

- **Mod manager:** install Task Board from [NOMM](https://github.com/Combat787/NOMM). New versions can take a while to show up.
- **By hand:** with the game closed, extract `TaskBoard.zip` from the
  [releases page](https://github.com/Peregrine7/NO-TaskBoard/releases) into the game folder, the one with `NuclearOption.exe`
  in it. Do the same to update. Your settings are kept.

Works alongside [UI Plus](https://github.com/deworadityapanji-ai/UIPlus). Problems or ideas? Open an
[issue](https://github.com/Peregrine7/NO-TaskBoard/issues).

## Features

### The TASK screen

Open the full-screen map and press **TASK**, under **MIS**. **TASK LIST** shows requests and what players are doing.
**PLAYER LIST** shows every friendly aircraft with its task, stage, destination and time to go. Click a row to find it on the map.

A green line beside a player means they have Task Board too.

<img src="docs/images/task-list.png" width="262" alt="The PLAYER LIST page, with each aircraft with its task, stage, destination and time to go">

### Lines on the map

**SHOW LINES** draws each aircraft's route on the map and minimap. Fainter lines are guesses.

| Task | Line |
|---|---|
| Strike, SEAD, anti-ship, drone strike | Red |
| Intercept, CAP, drone CAP | Orange |
| AWACS, missile defence | Yellow |
| Transport, CSAR (rescuing downed pilots) | Blue |
| Recon | Lilac |
| Escort | Pink |
| RTB | Green |

Change the colours in the game's settings, under **Accessibility**.

<img src="docs/images/lines-minimap.webp" width="419" alt="Task lines on the minimap in flight, with an escort line to the helicopter being escorted">

### The map menu

Press the **middle mouse button** on the map, on a spot, unit or task icon, to ping, set your task, request one or join one.

![The map menu, opened with the middle mouse button by default: in a fighter, where SET MY TASK offers INTERCEPT, CAP and RECON, and in a transport that is also armed for ground targets, where it offers STRIKE, SEAD, ANTI-SHIP, RECON, TRANSPORT and CSAR, with what to bring beside TRANSPORT](docs/images/map-menu.webp)

### Set your own task

Use the map menu, or press **SET TASK** and click the map. You only see tasks that suit your aircraft and its load.

- **On a unit,** the task follows it, then moves on to a similar one nearby once it is destroyed.
- **STRIKE** becomes ANTI-SHIP when you target a ship.
- **On the HUD,** an icon marks your task. **SHOW OBJECTIVE ON HUD** turns it on or off.
- **A short orange line** above an enemy on the HUD means another friendly aircraft has it targeted. A **pink line** beside it
  means somebody in your group does. Once they fire, a white and pink rung sinks down the lines and reaches the
  bottom when the missile or bomb hits. Yours is a green dot. The top is how long your own weapon would take from where you
  are, so a rung below it hits before a shot of yours would. Faint lines mean it is on its way, but nobody has the enemy
  targeted any more.
- **CLEAR** drops the task. It also ends when you land at a base or lose your aircraft.

When the job is done, the task ends and everybody on it is told: a recon area seen, air defences destroyed, cargo
on the ground, a base captured. Requests end the same way, whoever does the job.

Until you set one, Task Board works out what you are doing and marks it **(auto)**.

What the icons on the HUD mean. The map has the same ones, in the colour of the task:

<img src="docs/images/task-icons.png" width="760" alt="The HUD icon for each task. STRIKE: an arrow down onto the ground. SEAD: radar waves struck through. ANTI-SHIP: an arrow down onto waves. DRONE STRIKE: three arrows down. INTERCEPT: two arrowheads closing on a dot. CAP: a racetrack. DRONE CAP: a racetrack with three dots. AWACS: radar waves to both sides. MSL DEF: a shield. RECON: an eye. TRANSPORT: a parachute with a load. CSAR: a cross in a ring. RTB: a house">

### Ask your team

**HELP!** calls teammates to your aircraft. **CREATE REQUEST** asks for wingmen, an escort, or a task on the map. Right-click a
request in the list to join it.

The TASK LIST has what players ask for and set themselves first. **AUTO REQUESTS** come from the server, and **AUTO TASKS** are
worked out from what players are doing.

Ask for several things within 2 km, or several deliveries to one airbase, and they become one request in parts. That goes for
teammates' requests and the server's too. Join any part, or all that your aircraft can do, one after the other. The line on the
left has the colour of the part for you: red here for an attack aircraft, blue for a transport.

<img src="docs/images/request-parts.png" width="570" alt="One request in three parts: STRIKE in red, REPAIR and BASE CAPTURE in blue, all at Maris Airbase, with a red line on the left">

![Creating a task request from the map menu, joining it from the TASK LIST page, looking at the task with a key, and the Task HUD Icon](docs/images/request-and-join.webp)

### Join or escort

Right-click an aircraft in the list and choose **JOIN MISSION** to take on its task, or **ESCORT** to follow it and see
where it is going. Joining a transport without cargo of your own makes you its escort. The first player on a mission leads it,
and can pass that on with **MAKE LEADER**.

<img src="docs/images/join-and-escort.png" width="532" alt="Left: right-clicking a player on the TASK screen to join their mission or escort them. Right: an escort listed under the transport it is following">

<img src="docs/images/escort.webp" width="419" alt="Selecting a transport on the map, then right-clicking it in the list to escort it">

### Ping

Ping a place or unit from the map menu, or press **P** in flight to ping your selected target. Teammates with Task Board see
it on their maps and HUD.

### Keys

Set these in the game's flight controls, on a key or joystick button:

| Control | Default |
|---|---|
| **Task Board Map Menu** | Middle mouse button |
| **Task Board Ping Target** | P |
| **Task Board Look At Task**, turns your view to your task, or to your leader if they have no target. Also works for auto tasks and RTB | None |
| **Task Board Request Help** | None |

## What gets shared

- **Teammates with Task Board** see your task, requests and pings on their TASK screen and map. This goes through Steam, not chat.
- **Everyone else on your team** gets a line of team chat, such as `Ifrit flying CAP around Fd42`. **TEAM CHAT** turns this off.
- **Servers that support Task Board** are told your task, requests, calls for help and pings too. Some are told even with
  TEAM CHAT off. [More about servers](docs/SERVER.md).

Muted and blocked players cannot send you tasks.

## How it knows

Most tasks are **worked out** from each aircraft's targets, weapons, cargo and position, so some will be wrong. It only reads
your own side's aircraft, and shows enemies only where your side last knew them to be.

## Settings

In `BepInEx/config/TaskBoard.cfg`, created the first time you run the game with the mod:

| Setting | Default | What it does |
|---|---|---|
| `TaskScreen` | `true` | Adds the TASK button. Applies from the next mission. |
| `ShowLines` | `true` | The SHOW LINES button. |
| `ShareTask` | `true` | The TEAM CHAT button. |
| `ShareWithTaskBoard` | `true` | Shows your task to teammates with Task Board. Requests and calls for help are always shared. |
| `GuessTasks` | `true` | Works out a task for players who have not set one. |
| `PlaceNames` | `true` | Names nearby airbases beside the grid reference. |
| `TaskMarker` | `true` | The SHOW OBJECTIVE ON HUD button. |
| `CompassMarker` | `false` | Marks the way to your task on the HUD's compass. |
| `TargetedLines` | `true` | The lines above enemies that friendly aircraft have targeted. |
| `ShowMarkers` | `true` | Shows pings as the game's own objective markers. |
| `HudMarkers` | `3` | How many pings the HUD points at. `0` keeps them to the maps. |
| `Colours` section | As above | The line colours. |

## Build and test

[How Task Board works inside](https://peregrine7.github.io/NO-TaskBoard/dev/): diagrams, a simulator of its rules, and demos of what changed.

You need the .NET SDK (8 or later) and the game. If the game is not in the default Steam folder, create
`TaskBoard/GameDir.local.targets`:

```xml
<Project>
    <PropertyGroup>
        <GameDir>D:\SteamLibrary\steamapps\common\Nuclear Option</GameDir>
    </PropertyGroup>
</Project>
```

Then:

```
dotnet build TaskBoard/TaskBoard.csproj -c Release
dotnet run --project tests/TaskBoard.Tests
```

The DLL ends up in `TaskBoard/bin/Release/netstandard2.1/`.

To release: raise `<Version>` in `TaskBoard/TaskBoard.csproj` and `VERSION` in `docs/dev/nav.js`, commit, tag the commit `v<Version>`, and run
`scripts/package.ps1`, which makes the zip and its [NOMNOM](https://github.com/KopterBuzz/NOMNOM) entry in `dist/`.
Once published, `scripts/check-release.ps1` checks that the code, tag, release, DLL and NOMNOM entry all match.

## Credits

**[TomosBombos](https://github.com/Tomosnuclearbombos)** made the pings, the tasks from servers and the link with them.

Task Board began as an addition to [UI Plus](https://github.com/deworadityapanji-ai/UIPlus) by **deworadityapanji-ai**, and
still uses its small interface helpers and build setup. UI Plus itself descends from
[ChaseCamPlus by CarloApri](https://github.com/CarloApri/NO-ChaseCamPlus). See
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for details.

## License

MIT. See [LICENSE](LICENSE). This is an unofficial fan mod, not affiliated with the game's developers.
