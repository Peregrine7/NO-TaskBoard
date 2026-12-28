# Task Board

**See what every friendly aircraft is up to, and where it is going.**

> **AI-created:** most of this mod's code and documentation was written by AI (Anthropic's Claude Opus 5.6). Some of the code
> comes from UI Plus, [credited below](#credits), and from the author's HUD Declutter mod, which is also AI-created. A human
> made and edited the videos and screenshots, and provided the ideas, direction and in-game testing.

Task Board is a mod for Nuclear Option that adds a **TASK** screen to the full-screen map. It lists your side's aircraft,
players and AI, with their task, stage and approximate time to go, and draws a line on the map to where each one is headed.
You can also set your own task, share it with your team, and join or escort other aircraft.

Only you need it installed: the server and other players do not. [What a server can add](docs/SERVER.md) is optional.

![The full-screen map with the TASK screen open: lines from friendly aircraft to where they are going, boxes around selected enemies, and a player who has joined another on a strike](docs/images/overview.jpg)

## Features

### The TASK screen

Open the full-screen map and press **TASK**, under **MIS**. Each aircraft shows:

- **Pilot and airframe.**
- **Task:** STRIKE, SEAD, ANTI-SHIP, INTERCEPT, CAP, RECON, TRANSPORT, CSAR, ESCORT or RTB. A transport
  carrying Q-4D drones shows DRONE STRIKE or DRONE CAP, depending on how the drones are armed.
  AWACS is a C-75 or Medusa with its radar fitted, whatever else it carries. While either has a laser aboard
  and is targeting a missile it shows MSL DEF, missile defence, even if its pilot has set AWACS.
  It only shows RTB once it is landing, or heading home with the radar off.
  CSAR, combat search and rescue, is a player with a downed pilot selected, or landing within 2 km of one, in an
  aircraft that can pick them up. It covers pilots of either side.
- **Stage:** on ground, en route, active, RTB or landed, with a time to go based on the airframe's cruise speed.
- **Destination:** beside the task, the airbase or grid square it is heading for. Within 10 km of an airbase, that is
  named too, such as "NW of Maris Airport Fd42". Long names run onto a second line, and are cut at the end of that.
  Only airbases your side holds, or has found the enemy at, are named.
- **Target:** underneath, what it has selected to attack.

A thin line at the left of each player's row is **green** if they have Task Board and **grey** if they are not known to.
Players who have it are listed first, along with their group.

You, and everyone in your group if you have joined or are leading one, stay at the top while the list below scrolls. The
screen opens on **TASK LIST**, which shows [what needs doing](#ask-your-team). The **PLAYER LIST** button, on the right, shows the list
of aircraft.

Click an aircraft in the list to centre the map on it. While you are dead or spectating, the camera follows it too. Click a
friendly aircraft on the map and the list scrolls to it and highlights it.

<img src="docs/images/task-list.png" width="262" alt="The TASK screen, listing each aircraft with its task, stage, destination and time to go">

### Lines on the map and minimap

**SHOW LINES** draws each aircraft's route on both maps. It is on by default and remembers your choice.

| Task | Line |
|---|---|
| Strike, SEAD, anti-ship, drone strike | Red |
| Intercept, CAP, drone CAP | Orange |
| AWACS, missile defence | Yellow |
| Transport, CSAR | Blue |
| Recon | Lilac |
| Escort | Pink |
| RTB | Green, to the nearest airbase that aircraft can land at |

To change these colours, open the game's settings, then **Accessibility**, and scroll down to **Task Board**.

A line to a selected enemy or downed pilot ends in a box around it. A line to anywhere else ends in the task's icon.

Guesses are drawn fainter than known destinations. The faintest are only a guess at a likely
area or, for attackers, the nearest known enemy group on the ground or objective.

<img src="docs/images/lines-minimap.webp" width="419" alt="Task lines on the minimap in flight, with an escort line to the helicopter being escorted">

### The map menu

Press the **middle mouse button** on the full-screen map, on a spot, a unit or an icon:

- **PING**, with **ENEMY** and **DEFEND** beside it, [points it out](#ping) to your team.
- **SET MY TASK** opens the tasks [for you](#set-your-own-task), as far as your aircraft and its load are fit for them.
- **REQUEST TASK** opens the tasks to [ask your team](#ask-your-team) for.
- **JOIN TASK** comes first on the icon of a teammate's task or of a request, or whatever else that request takes, such as
  **ASSIST** on a call for help.
- **CANCEL PING**, **CANCEL TASK** and **CANCEL HELP** take back what you have open.

Press the button again to close the menu. Until you have an aircraft the game itself uses the middle button, to move the camera.

![The map menu, opened with the middle mouse button by default: in a fighter, where SET MY TASK offers INTERCEPT, CAP and RECON, and in a transport that is also armed for ground targets, where it offers STRIKE, SEAD, ANTI-SHIP, RECON, TRANSPORT and CSAR, with what to bring beside TRANSPORT](docs/images/map-menu.webp)

### Set your own task

Press **SET TASK** and click the map, or use [the map menu](#the-map-menu), and choose. The menu offers what your aircraft and its load are fit for,
each in the colour of its line. You need an aircraft for this and for joining or escorting, though it may still be parked. Your stage then updates by itself: en route, active, and RTB once you run out
of weapons, head home or leave the area. Landing at a base or losing your aircraft ends the task,
and **CLEAR** drops it at any time. Until you set one, Task Board works out what you are doing and
marks it **(auto)**. To show **NO TASK** for players who have not set one, turn `GuessTasks` off in the [settings](#settings).

**ANTI-SHIP** is behind the arrow beside **STRIKE**. A plain STRIKE becomes ANTI-SHIP by itself once you select a ship, and
goes back once you select something on the ground.

**Click a unit** instead of an empty spot and the task goes with it. The menu names the unit and offers only what makes
sense for it, such as INTERCEPT for a missile. STRIKE on a ship is always ANTI-SHIP. A downed pilot offers CSAR, and a friendly aircraft
JOIN MISSION and ESCORT. **THIS PLACE** gives the usual menu for the spot under it.
Select a similar enemy nearby instead, and the task moves to that one. When the unit is destroyed, the task moves on to a
similar one nearby: another nuclear missile within 30 km, say, a ship within 20 km, or for SEAD another air defence within 3 km
of the first. The same type comes first. With none in the next 30 seconds, the task is over. SEAD at a place is over once every air
defence your side knows of within 3 km of it is destroyed.

Lock something your task is not about, such as a helicopter on the way to a SEAD target, and it gets a line of its own, marked
INTERCEPT. Your task stays where it was.

On your HUD, the task's icon from the map, in green, marks the place, or sits just above the target's marker. Places for
CAP, intercepts, AWACS and missile defence are level with you, and all others are on the ground. Once you are heading home it
marks the airbase. The one over a place fades out while you look straight at it, so that it does not cover what is there. The
**SHOW OBJECTIVE ON HUD** button at the top of the TASK screen turns it on and off. It is on by default and remembers your
choice.

To **look at your task**, bind **Task Board Look At Task** in the game's flight controls. It has no key until you give it
one. The view stays on the place, target or aircraft you escort until you press it again or press Center. It works in the
cockpit, chase and orbit views.

### Join or escort another aircraft

Right-click a player or an AI aircraft in the list and choose **JOIN MISSION** to take on their task, or **ESCORT** to follow
them. Groups are listed together under their leader. Your own row is the dark one.

**The first player on a mission leads it.** Join a request that somebody has already taken on, or a player who has joined
someone, and you go under that mission's leader, with a pink line to them on the map. Players who only happen to be on the same
task are left alone. The leader can right-click somebody who joined and choose **MAKE LEADER**. When
the leader dies, lands, leaves the game or clears the task, the next player who joined leads it. This needs Task Board 0.1.8 or
later on both sides: older versions still join and share, but cannot be given the lead.

<img src="docs/images/join-and-escort.png" width="532" alt="Left: right-clicking a player on the TASK screen to join their mission or escort them. Right: an escort listed under the transport it is following">

<img src="docs/images/escort.webp" width="419" alt="Selecting a transport on the map, then right-clicking it in the list to escort it">

On your HUD, the aircraft you have joined or are escorting has a second triangle just outside its marker, in the escort colour.
Others who joined the same mission have only the tip of it.
With the `CompassMarker` [setting](#settings) on, a triangle on the compass shows the way to your task.
It also works on the heading tape of UI Plus's Tactical style.

### Ask your team

The **TASK LIST** page lists what your team needs and what players are doing. Its button counts the requests nobody has taken,
and turns red when somebody calls for help.

![Requesting SEAD from the map menu, joining the request from the TASK LIST page, looking at the task with a key, and the task's icon on the HUD](docs/images/request-and-join.webp)

<img src="docs/images/tasks-page.jpg" width="262" alt="The TASK LIST page: a CAP request with the player who joined it underneath, then player tasks grouped by kind and place, and a helicopter on its way to a downed pilot marked CSAR">

- **HELP!** calls teammates to your aircraft. They choose **ASSIST** on it, in the list or on the map, to escort you. The call follows you, and ends after 3 minutes, when you land at a base or lose the
  aircraft, or when you press it again.
  Whoever you follow can answer too: you then stop following them. That takes 0.1.7 or later on both sides. To call without opening the map, bind **Task Board Request Help** in the game's
  flight controls, to a key or a joystick button. It has no key until you give it one.

  <img src="docs/images/help-key.png" width="520" alt="Task Board Request Help in the game's controls, set to Ctrl + Shift + Z">

- **CREATE REQUEST** offers three kinds. You can have three at a time, beside HELP!, though only one
  each of JOIN ME and REQUEST ESCORT. Right-click one to remove it, or to join it yourself
  if it is a task on the map. It goes after 5 minutes with
  nobody on it.
  - **JOIN ME** asks for wingmen on whatever you are doing, and **REQUEST ESCORT** for an escort. Your own mission is
    listed underneath. Both follow your aircraft, and end when you land at a base or lose it.
  - **CLICK MAP:** click the map, or a unit on it, and choose what you want done. A request about a unit follows it, as
    [your own task](#set-your-own-task) does. It also ends once the enemies you had selected there are
    destroyed, or for CSAR once the pilots there are picked up.

    The arrow beside **TRANSPORT** opens what to bring: **BASE CAPTURE**, **RESUPPLY**, **REPAIR** (a repair vehicle) or
    **AIR DEFENCE** on land, and **NAVAL RESUPPLY** at sea or on one of your ships. TRANSPORT itself asks for any of them.
    **SET TASK** and **SET MY TASK** have the same arrow, with only what you have aboard or on the hook. With nothing for it there is no arrow.

  <img src="docs/images/create-request.png" width="122" alt="The CREATE REQUEST menu: JOIN ME, REQUEST ESCORT, CLICK MAP and CANCEL">

  <img src="docs/images/click-map.jpg" width="222" alt="After CLICK MAP: the list of tasks to ask for, each in the colour of its line, over the map">

- **Requests** nobody has taken come first, then those with players on them, who are listed underneath.
  Players already flying the same task near there are moved under the request and shown as nearby until somebody joins it.
  Going for the very aircraft or missile somebody asked to have intercepted counts as joined, unless that player has set another task.
  CAP and intercepts in the same area count as joined, whichever of the two you asked for, and so does any kind of transport
  to the same place. The line in team chat
  says how many, such as `Requesting CAP north of Maris Airport Fd42 (2 already on it)`.
- **Tasks from the server** are listed with the requests, on servers that have them. Any number of players can join one.
- **Player tasks** come after: what players have set for themselves, then, fainter, what Task Board works out they are doing.
  The same task near the same place is listed once, with everybody on it underneath. CAP and intercepts in the same area
  are listed together, and so are SEAD and strikes, on ships as well.

Click a task to see where it is. Right-click it and choose **JOIN TASK** to make it yours, or **JOIN MISSION**, **ESCORT** or **ASSIST** for
somebody who asks for wingmen, an escort or help. JOIN TASK is dim when your aircraft and its load are not fit for it, but still works.

Teammates with this version of Task Board see requests in their list and on their map. With **TEAM CHAT** on, everybody
else gets a line of team chat, such as `Requesting a strike on Maris Airport Fd42`.

### Ping

Point something out to your team, without typing:

- **On the map,** for a minute: choose **PING**, **ENEMY** or **DEFEND** in [the map menu](#the-map-menu), or after **SET TASK**
  and a click. On a unit, the ping goes with it, as for a selected target.
- **Your selected target:** press **P** in flight. The marker sits on the target for as long as your side sees it, up to
  five minutes. Once it is out of sight the marker stays where the target was **last seen**, says so, and goes after another
  minute and a half, unless your side finds it again.

Teammates with Task Board see a ping as one of the game's **own objective markers**, with your name, on both maps and the HUD. The
mission's own markers stay as they are: the HUD points at up to three pings **besides** them, the nearest first.
You have one ping at a time, and can make a new one every five seconds, up to six a minute. To change the keys, or use joystick buttons, bind
**Task Board Ping Target** and **Task Board Map Menu** in the game's flight controls. With nothing bound, the map menu stays on
the middle mouse button.

With **TEAM CHAT** on, everyone else on your team gets a line of team chat, such as `Enemy at Fd42`, at most one every ten seconds.

### Share with your team

**Teammates with Task Board** see the task you set, its exact place and its stage on their TASK screen and map, without you
doing anything. This goes straight from your game to theirs through Steam, not through chat, and stays up to
date by itself. Some servers are told as well: see the end of this section.

**Everyone else on your team** gets **one line of team chat under your name** when you set a task, such as
`Ifrit flying CAP around Fd42`. Nothing more is posted as you fly, land or clear the task. The **TEAM CHAT** button turns
these lines on and off. It is on by default and remembers your choice.

Your game also tells teammates' games that you have Task Board, for the green line in their list. Players with an older
version and no task to share look the same as those without the mod.

Task Board only accepts tasks from players on your own side whom you have not muted or blocked, and asks Steam to use its
relays, so that players do not see each other's IP address.

**Some servers know Task Board.** Your game tells those your task, requests, calls for help and pings:

- A server that **writes to the team itself** does so in place of your line of team chat. With **TEAM CHAT** off it is told none
  of this. Its lines are not team chat, so muting a player does not hide theirs.
- Any other server that knows Task Board, for instance to show markers, is told **even with TEAM CHAT off**. The button then only
  stops the lines of team chat.
- Either way the server learns that you have Task Board, and which of its own tasks you join.

[docs/SERVER.md](docs/SERVER.md) says what such a server does.

## How it knows

Most tasks are **worked out, not reported**. Task Board looks at each aircraft's selected targets, weapons, cargo and
position, so it is sometimes wrong. Guesses have fainter lines on the map.

- It takes more than a token load of ground weapons to count as an attacker, even alongside air-to-air missiles.
- After a target is destroyed or deselected, a strike stays where that target was until the aircraft leaves.
- Tasks that teammates share are marked **(shared)** and use the stage they report.

It only reads **your own side's** aircraft. Enemy targets are placed where your side last knew them to be, so it does not
reveal anything the game hides from you.

## Install

Needs [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) and was built for Nuclear Option 0.35.

**With a mod manager:** find Task Board in [NOMM](https://github.com/Combat787/NOMM) and install it there. A new version can
take a while to show up.

**By hand:** with the game closed, download `TaskBoard.zip` from the
[releases page](https://github.com/Peregrine7/NO-TaskBoard/releases) and extract it into the game folder, the one
with `NuclearOption.exe` in it. To update, do the same and replace the files. Your settings are kept.

Something wrong or missing? Tell us in the [issues](https://github.com/Peregrine7/NO-TaskBoard/issues).

It works on its own, and is meant to work alongside [UI Plus](https://github.com/deworadityapanji-ai/UIPlus).

## Settings

In `BepInEx/config/TaskBoard.cfg`, created the first time you run the game with the mod:

| Setting | Default | What it does |
|---|---|---|
| `TaskScreen` | `true` | Adds the TASK button. Applies from the next mission. |
| `ShowLines` | `true` | Draws the lines. Same as the SHOW LINES button. |
| `ShareTask` | `true` | Posts a line of team chat when you set a task, make a request, call for help or ping. Same as the TEAM CHAT button. |
| `ShareWithTaskBoard` | `true` | Shows the task you set to teammates with Task Board. Requests, calls for help and answers to them reach them either way. |
| `GuessTasks` | `true` | Works out a task for players who have not set one. AI aircraft always show one. |
| `PlaceNames` | `true` | Names the airbase beside the grid reference for places within 10 km of one. |
| `TaskMarker` | `true` | Marks the task you have set or joined on the HUD with the task's icon. Same as the SHOW OBJECTIVE ON HUD button. |
| `CompassMarker` | `false` | Marks the way to your task on the HUD's compass, in the task's colour. |
| `ShowMarkers` | `true` | Shows pings as the game's own objective markers. |
| `HudMarkers` | `3` | How many of them the HUD points at, besides the mission's own. `0` keeps them to the maps. |
| `Colours` section | As above | The line colours. Easier to change on the game's Accessibility settings page. |

## Build and test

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

To release: raise `<Version>` in `TaskBoard/TaskBoard.csproj`, commit, tag the commit `v<Version>`, and run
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
