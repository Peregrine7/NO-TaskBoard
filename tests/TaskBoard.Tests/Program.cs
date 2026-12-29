using TaskBoard;

int checks = 0, failures = 0;

void Fail(string message)
{
    failures++;
    Console.Error.WriteLine("FAIL: " + message);
}

void Expect(bool actual, bool expected, string description)
{
    checks++;
    if (actual != expected)
        Fail(description + $": expected {expected}, got {actual}");
}

void Near(float actual, float expected, string description)
{
    checks++;
    if (!(Math.Abs(actual - expected) <= 0.00001f))
        Fail(description + $": expected {expected}, got {actual}");
}

// Aircraft tasks: judged only from what a client can see.
var bomber = new FlightFacts { Armed = true, AnyAmmo = true, SurfaceRole = 2f, AirRole = 0.5f, WeaponRange = 8000f };
void Task(FlightFacts facts, FlightTask task, FlightPhase phase, bool likely, string name)
{
    var got = FlightRules.Resolve(facts);
    Expect(got.Task == task && got.Phase == phase && got.Likely == likely, true,
        $"{name}: got {got.Task} {got.Phase} likely={got.Likely}");
}
Task(bomber with { OnGround = true }, FlightTask.Strike, FlightPhase.Ground, true, "Parked bomber is a likely strike");
Task(bomber, FlightTask.Strike, FlightPhase.EnRoute, true, "Climbing out without a target stays likely");
Task(bomber with { SurfaceRole = 0f }, FlightTask.Cap, FlightPhase.EnRoute, true, "Air-to-air loadout is a likely CAP");
Task(bomber with { RadarRole = 3f }, FlightTask.Sead, FlightPhase.EnRoute, true, "Anti-radar loadout is a likely SEAD");
Task(new FlightFacts(), FlightTask.None, FlightPhase.EnRoute, true, "Unarmed aircraft has no invented task");
Task(bomber with { Target = TargetKind.Surface, TargetDistance = 30000f }, FlightTask.Strike, FlightPhase.EnRoute, false, "Target out of range");
Task(bomber with { Target = TargetKind.Surface, TargetDistance = 8000f }, FlightTask.Strike, FlightPhase.Active, false, "Target in range");
Task(bomber with { Target = TargetKind.Air, TargetDistance = 9000f }, FlightTask.Intercept, FlightPhase.EnRoute, false, "Real target beats loadout");
Task(bomber with { Target = TargetKind.Ship }, FlightTask.AntiShip, FlightPhase.Active, false, "Ship target");
var detour = bomber with { Human = true, Target = TargetKind.Air, TargetDistance = 5000f };
Task(detour, FlightTask.Strike, FlightPhase.EnRoute, true, "A player's strike does not become an intercept by itself");
Task(detour with { Asked = true }, FlightTask.Intercept, FlightPhase.Active, false, "Unless a teammate asked for that very one");
Task(detour with { Asked = true, WeaponRange = 0f }, FlightTask.Strike, FlightPhase.EnRoute, true, "But not with nothing to shoot it with");
Expect(FlightRules.IsAside(FlightTask.Sead, TargetKind.Air) && FlightRules.IsAside(FlightTask.Strike, TargetKind.Air) && FlightRules.IsAside(FlightTask.Cap, TargetKind.Surface), true, "Nothing to do with the task");
Expect(FlightRules.IsAside(FlightTask.Sead, TargetKind.Radar) || FlightRules.IsAside(FlightTask.Sead, TargetKind.Surface) || FlightRules.IsAside(FlightTask.Intercept, TargetKind.Air)
    || FlightRules.IsAside(FlightTask.Recon, TargetKind.Air) || FlightRules.IsAside(FlightTask.Cap, TargetKind.None), false, "What the task could be about");
Task(bomber with { Target = TargetKind.Radar }, FlightTask.Sead, FlightPhase.Active, false, "Radar target");
Task(bomber with { AnyAmmo = false, Target = TargetKind.Surface }, FlightTask.Rtb, FlightPhase.Rtb, false, "Winchester returns even with a target");
Task(bomber with { OrdnanceSpent = true }, FlightTask.Rtb, FlightPhase.Rtb, false, "Only guns left and no target returns");
Task(bomber with { OrdnanceSpent = true, Target = TargetKind.Air }, FlightTask.Intercept, FlightPhase.Active, false, "Only guns left but still fighting");
Task(new FlightFacts { CargoLoaded = true, Target = TargetKind.Surface }, FlightTask.Transport, FlightPhase.EnRoute, false, "AI delivers cargo first");
Task(new FlightFacts { CargoLoaded = true, Human = true, Target = TargetKind.Surface, WeaponRange = 5000f }, FlightTask.Strike, FlightPhase.Active, false, "Player with cargo can attack");
Task(bomber with { HeadingHome = true }, FlightTask.Rtb, FlightPhase.Rtb, false, "Heading home without a target");
Task(bomber with { HeadingHome = true, HasObjective = true, ObjectiveDistance = 5000f }, FlightTask.Strike, FlightPhase.Active, true, "AI flies to objectives before going home");
Task(bomber with { Human = true, HasObjective = true, ObjectiveDistance = 5000f }, FlightTask.Strike, FlightPhase.EnRoute, true, "Objectives are not assumed for players");
var convoy = bomber with { Human = true, LastTarget = TargetKind.Surface, LastTargetDistance = 4000f };
Task(convoy, FlightTask.Strike, FlightPhase.Active, true, "Target destroyed: still striking there");
Task(convoy with { HeadingHome = true }, FlightTask.Strike, FlightPhase.Active, true, "Close to the last target, facing home means nothing");
Task(convoy with { HeadingHome = true, LastTargetDistance = 15000f }, FlightTask.Rtb, FlightPhase.Rtb, false, "Away from it, facing home is going home");
Task(convoy with { LastTargetDistance = 15000f }, FlightTask.Strike, FlightPhase.EnRoute, true, "Away from it but not going home");
Task(convoy with { LastTarget = TargetKind.Ship }, FlightTask.AntiShip, FlightPhase.Active, true, "The last target names the task");
Task(convoy with { SurfaceSpent = true }, FlightTask.Rtb, FlightPhase.Rtb, true, "Close to the last target with nothing left for it");
Task(bomber with { Landing = true, Target = TargetKind.Air }, FlightTask.Rtb, FlightPhase.Rtb, false, "Landing beats a stale target");

// A player who came with a nuke and bombs, and selects an enemy aircraft with only short-range missiles left.
var nuker = bomber with { Human = true, WeaponRange = 8000f, Target = TargetKind.Air, TargetDistance = 40000f };
Task(nuker with { SurfaceSpent = true }, FlightTask.Rtb, FlightPhase.Rtb, true, "Bombs gone: a distant aircraft is not an intercept");
Task(nuker with { SurfaceSpent = true, Target = TargetKind.None }, FlightTask.Rtb, FlightPhase.Rtb, true, "Bombs gone and nothing selected");
Task(nuker with { SurfaceSpent = true, TargetDistance = 6000f }, FlightTask.Rtb, FlightPhase.Rtb, true, "Bombs gone: an aircraft in missile range is secondary");
Task(nuker with { TargetDistance = 6000f }, FlightTask.Strike, FlightPhase.EnRoute, true, "Bombs aboard: an aircraft in missile range is secondary");
Task(nuker, FlightTask.Strike, FlightPhase.EnRoute, true, "Bombs aboard: a distant aircraft does not change the task");
Task(nuker with { Target = TargetKind.Surface }, FlightTask.Strike, FlightPhase.EnRoute, false, "Bombs aboard and a ground target");
Task(nuker with { SurfaceSpent = true, OnGround = true }, FlightTask.Strike, FlightPhase.Ground, true, "Landed again");
Task(nuker with { Human = false, SurfaceSpent = true }, FlightTask.Intercept, FlightPhase.EnRoute, false, "AI only selects what it is going for");
var fighter = nuker with { AirRole = 5f, SurfaceRole = 0f };
Task(fighter, FlightTask.Intercept, FlightPhase.EnRoute, false, "A fighter closing on a distant aircraft");
Task(fighter with { Target = TargetKind.Surface, WeaponRange = 0f }, FlightTask.Cap, FlightPhase.EnRoute, true, "A fighter cannot strike with nothing that hurts the target");
Task(fighter with { AirSpent = true, Target = TargetKind.None }, FlightTask.Rtb, FlightPhase.Rtb, true, "A fighter out of missiles");
Expect(FlightRules.Spent(FlightTask.Cap, nuker with { SurfaceSpent = true }), false, "Dropping bombs does not end a CAP");

// A C-75 with Q-4D drones. Only the names of the loads tell them apart.
Expect(FlightRules.DroneTask("Q-4D (A2G)", FlightTask.None) == FlightTask.DroneStrike, true, "A2G drones are a strike");
Expect(FlightRules.DroneTask("Q-4D (A2A)", FlightTask.None) == FlightTask.DroneCap, true, "A2A drones are a CAP");
Expect(FlightRules.DroneTask("Q-4D (A2A)", FlightTask.DroneStrike) == FlightTask.DroneStrike, true, "Both kinds are a strike");
Expect(FlightRules.DroneTask("Q-4D (A2G)", FlightTask.DroneCap) == FlightTask.DroneStrike, true, "In either order");
Expect(FlightRules.DroneTask(null, FlightTask.None) == FlightTask.DroneStrike, true, "A drone without a name");
var carrier = new FlightFacts { CargoLoaded = true, Drones = FlightTask.DroneStrike, HasObjective = true, ObjectiveDistance = 50000f };
Task(carrier, FlightTask.DroneStrike, FlightPhase.EnRoute, false, "AI bringing drones");
Task(carrier with { ObjectiveDistance = 15000f }, FlightTask.DroneStrike, FlightPhase.Active, false, "AI within drop range");
Task(carrier with { Drones = FlightTask.DroneCap }, FlightTask.DroneCap, FlightPhase.EnRoute, false, "AI bringing fighter drones");
Task(carrier with { OnGround = true }, FlightTask.DroneStrike, FlightPhase.Ground, true, "Drones loaded, still parked");
Task(carrier with { Human = true, ObjectiveDistance = 1000f }, FlightTask.DroneStrike, FlightPhase.EnRoute, false, "Objectives are not assumed for players with drones");
Task(carrier with { Human = true, Target = TargetKind.Surface, TargetDistance = 15000f }, FlightTask.DroneStrike, FlightPhase.Active, false, "Player with drones near a target");
Task(carrier with { Drones = FlightTask.None }, FlightTask.Transport, FlightPhase.EnRoute, false, "Other cargo is still a transport");
Task(new FlightFacts { HeadingHome = true }, FlightTask.Rtb, FlightPhase.Rtb, false, "Drones away and flying home");
Expect(FlightRules.ForWingman(FlightTask.DroneStrike) == FlightTask.Strike && FlightRules.ForWingman(FlightTask.DroneCap) == FlightTask.Cap
    && FlightRules.ForWingman(FlightTask.Sead) == FlightTask.Sead, true, "Joining a drone carrier");

// Seen in play: a C-75 with only its anti-missile laser, listed as CAP.
Expect(FlightRules.IsDefence(false, 0.01f, 0f, 0f, 0.2f), true, "The C-75 and EW-25 laser is defence");
Expect(FlightRules.IsDefence(false, 0.93f, 0f, 0f, 0.56f), false, "A missile that can also hit missiles is a weapon");
Expect(FlightRules.IsDefence(false, 0f, 0.48f, 0f, 0f), false, "So is a bomb");
// The C-75 and the Medusa: AWACS with the radar fitted, whatever else is aboard, and MSL DEF while the laser is on a missile.
var laserOnly = new FlightFacts { Human = true };
Task(laserOnly, FlightTask.None, FlightPhase.EnRoute, true, "Only the laser aboard, and no missile about");
Task(laserOnly with { Lasing = true }, FlightTask.MissileDefence, FlightPhase.Active, false, "Its laser on a missile");
Task(laserOnly with { SurfaceRole = 1f, Armed = true, AnyAmmo = true }, FlightTask.Strike, FlightPhase.EnRoute, true, "No radar: what it carries decides");
Task(laserOnly with { SurfaceRole = 1f, Armed = true, AnyAmmo = true, Lasing = true, Target = TargetKind.Air }, FlightTask.MissileDefence,
    FlightPhase.Active, false, "Until the laser is on a missile");
Task(laserOnly with { CargoLoaded = true }, FlightTask.Transport, FlightPhase.EnRoute, false, "Cargo and a laser");
Task(laserOnly with { CargoLoaded = true, Lasing = true }, FlightTask.MissileDefence, FlightPhase.Active, false, "Defending itself with cargo aboard");
var radarPlane = laserOnly with { RadarFitted = true };
Task(radarPlane, FlightTask.Awacs, FlightPhase.EnRoute, true, "The radar makes it an AWACS");
Task(radarPlane with { Lasing = true, Target = TargetKind.Air }, FlightTask.MissileDefence, FlightPhase.Active, false, "AWACS with its laser on a missile");
Task(radarPlane with { Lasing = true, HeadingHome = true }, FlightTask.MissileDefence, FlightPhase.Active, false, "Also on its way home");
Task(radarPlane with { OnGround = true }, FlightTask.Awacs, FlightPhase.Ground, true, "AWACS, still parked");
// The same with a task its pilot has set: only AWACS gives way, and only while there is a missile.
foreach (var (set, lasing, parked, shown) in new[] { (FlightTask.Awacs, true, false, FlightTask.MissileDefence), (FlightTask.Awacs, false, false, FlightTask.Awacs),
    (FlightTask.Awacs, true, true, FlightTask.Awacs), (FlightTask.Transport, true, false, FlightTask.Transport), (FlightTask.MissileDefence, false, false, FlightTask.MissileDefence) })
    foreach (FlightPhase phase in new[] { FlightPhase.EnRoute, FlightPhase.Active, FlightPhase.Rtb })
    {
        FlightIntent got = FlightRules.WhileSet(new FlightIntent(set, phase), radarPlane with { Lasing = lasing, OnGround = parked });
        Expect(got.Task == shown && got.Phase == (shown == set ? phase : FlightPhase.Active), true, $"Set to {set}, lasing {lasing}, parked {parked}, {phase}");
    }
Task(radarPlane with { HeadingHome = true }, FlightTask.Rtb, FlightPhase.Rtb, false, "AWACS flying home");
Task(radarPlane with { HeadingHome = true, RadarOn = true }, FlightTask.Awacs, FlightPhase.EnRoute, true, "Pointed at its base with the radar on");
Task(radarPlane with { Landing = true, RadarOn = true }, FlightTask.Rtb, FlightPhase.Rtb, false, "Landing, radar or not");
foreach (bool working in new[] { true, false })
{
    var orbit = new StationTracker();
    orbit.Update(new StationFacts { Distance = 0f, Radius = 10000f, Working = working }, 0f);
    orbit.Update(new StationFacts { Distance = 50000f, Radius = 10000f, Working = working, Homeward = true }, 1f);
    Expect(orbit.Update(new StationFacts { Distance = 50000f, Radius = 10000f, Working = working, Homeward = true }, 60f) == (working ? FlightPhase.Active : FlightPhase.Rtb), true, $"Set to AWACS and off station, radar on {working}");
}
Task(radarPlane with { Human = false, HasObjective = true, ObjectiveDistance = 1000f }, FlightTask.Awacs, FlightPhase.EnRoute, true, "The AI's AWACS");

// The compass: 45 degrees to each side, the shorter way round.
foreach (var (bearing, heading, at, past) in new[] { (90f, 90f, 0f, 0), (100f, 55f, 0.5f, 0), (10f, 350f, 20f / 90f, 0), (350f, 10f, -20f / 90f, 0),
    (180f, 90f, 0.5f, 1), (-90f, 0f, -0.5f, -1), (350f, 100f, -0.5f, -1), (-170f, 170f, 20f / 90f, 0) })
{
    Near(FlightRules.OnCompass(bearing, heading, FlightRules.CompassSpan, out int beyond), at, $"Bearing {bearing} while heading {heading}");
    Expect(beyond == past, true, $"Bearing {bearing} while heading {heading} is beyond {past}, got {beyond}");
}

// UI Plus's tape shows 112 degrees. Headings read off the compass can be off by whole turns.
Near(FlightRules.OnCompass(146f, 90f, 112f, out int wider), 0.5f, "The end of a wider compass");
Near(FlightRules.OnCompass(20f, 370f, 90f, out wider), 10f / 90f, "A heading a turn too far");

// Picking up a downed pilot.
var rescuer = new FlightFacts { Human = true, Rescue = true, RescueDistance = 8000f };
Task(rescuer, FlightTask.Csar, FlightPhase.EnRoute, false, "On the way to a pilot");
Task(rescuer with { RescueDistance = 400f }, FlightTask.Csar, FlightPhase.Active, false, "At the pilot");
Task(rescuer with { RescueDistance = 400f, OnGround = true }, FlightTask.Csar, FlightPhase.Active, false, "Landed beside the pilot");
Task(rescuer with { OnGround = true }, FlightTask.Csar, FlightPhase.Ground, false, "Pilot selected before take-off");
Task(rescuer with { CargoLoaded = true, Armed = true, HeadingHome = true }, FlightTask.Csar, FlightPhase.EnRoute, false, "Cargo or no ammunition does not change it");
Expect(FlightRules.IsLandingSpeed(20f, 50f), true, "Coming in to land");
Expect(FlightRules.IsLandingSpeed(80f, 50f), false, "Passing by with fixed gear");
Expect(FlightRules.IsLandingSpeed(20f, 800f), false, "Hovering high up");
Expect(new Load { Rescue = true }.Suits(FlightTask.Csar), true, "Room for a pilot");
Expect(new Load { Cargo = true }.Suits(FlightTask.Csar), false, "No room for a pilot");
Expect(FlightRules.NeedsWeapons(FlightTask.Csar), false, "A rescue goes on without ammunition");

// Icons: something drawn, all different, and nothing at the edges that would show as a box.
var drawn = new System.Collections.Generic.HashSet<string>();
foreach (FlightTask task in Enum.GetValues(typeof(FlightTask)))
{
    if (task == FlightTask.Escort) continue;
    byte[] icon = TaskIcons.Draw(task);
    int solid = 0, edge = 0;
    for (int i = 0; i < icon.Length; i++)
    {
        if (icon[i] > 200) solid++;
        int x = i % TaskIcons.Size, y = i / TaskIcons.Size;
        if (x == 0 || y == 0 || x == TaskIcons.Size - 1 || y == TaskIcons.Size - 1) edge += icon[i];
    }
    Expect(solid > 200 && solid < icon.Length / 2, true, $"{task} icon has a symbol: {solid}");
    Near(edge, 0f, $"{task} icon has clear edges");
    Expect(drawn.Add(Convert.ToBase64String(icon)), true, $"{task} icon is its own");
    if (args.Length > 0) System.IO.File.WriteAllBytes(System.IO.Path.Combine(args[0], task + ".raw"), icon);
}
Task(radarPlane with { AirRole = 5f, Armed = true, AnyAmmo = true }, FlightTask.Awacs, FlightPhase.EnRoute, true, "AWACS with self-defence missiles");
Task(radarPlane with { SurfaceRole = 1f, Armed = true, AnyAmmo = true }, FlightTask.Awacs, FlightPhase.EnRoute, true, "The radar comes before bombs");
// Seen in play: a Medusa with anti-radar missiles, listed as ANTI-SHIP.
var arad = radarPlane with { RadarRole = 1f, Armed = true, AnyAmmo = true, WeaponRange = 50000f, Target = TargetKind.Ship, TargetDistance = 30000f };
Task(arad, FlightTask.Awacs, FlightPhase.EnRoute, true, "AWACS with anti-radar missiles and a ship selected");
Task(arad with { Human = false }, FlightTask.Awacs, FlightPhase.EnRoute, true, "The same flown by the AI");
Task(arad with { Target = TargetKind.None, LastTarget = TargetKind.Ship, LastTargetDistance = 5000f }, FlightTask.Awacs, FlightPhase.EnRoute, true, "Nor after attacking it");
Task(radarPlane with { CargoLoaded = true }, FlightTask.Transport, FlightPhase.EnRoute, false, "And cargo");
Task(radarPlane with { AirRole = 5f, Armed = true, OrdnanceSpent = true, AirSpent = true }, FlightTask.Awacs, FlightPhase.EnRoute, true,
    "AWACS that has fired its missiles is still AWACS");
Near(FlightRules.StationRadius(FlightTask.DroneStrike, new FlightFacts()), FlightRules.DroneRange, "Drones are dropped from further out");
Expect(FlightRules.ForWingman(FlightTask.Awacs) == FlightTask.Cap, true, "Joining an AWACS");
Expect(FlightRules.IsDefence(true, 0.79f, 0.35f, 0f, 0.8f), false, "And any gun");

// Where transports are probably going.
Near(FlightRules.RepairNeed(1f, 20000f), 0f, "An intact airbase needs no engineers");
Expect(FlightRules.RepairNeed(0f, 20000f) > FlightRules.RepairNeed(0.5f, 20000f), true, "A bare field needs them most");
Expect(FlightRules.RepairNeed(0f, 20000f) > FlightRules.RepairNeed(0f, 60000f), true, "Nearer fields come first");
Near(FlightRules.RepairNeed(0f, 150000f), 0f, "Too far to help");
Expect(FlightRules.HeadingScore(20000f, 45f, 80f).HasValue, false, "A player flying past is not going there");
// Seen in play: a UH-90 on 305 degrees, with a capture airbase 24 km off at 279 and another 55 km off at 297.
Expect(FlightRules.HeadingScore(24000f, 26f, 94f, true) < FlightRules.HeadingScore(54500f, 8f, 94f, true), true, "The near airbase beats the far one dead ahead");
Expect(FlightRules.HeadingScore(24000f, 26f, 94f) < FlightRules.HeadingScore(54500f, 8f, 94f), true, "Also without an objective");
Expect(FlightRules.HeadingScore(24000f, 58f, 94f, true) > FlightRules.HeadingScore(54500f, 2f, 94f, true), true, "Until it is clearly being passed by");
Expect(FlightRules.HeadingScore(60000f, 50f, 80f, true) < FlightRules.HeadingScore(5000f, 0f, 80f), true, "Troops: the airbase the mission wants captured comes first");
Expect(FlightRules.HeadingScore(20000f, 120f, 80f, true).HasValue, false, "But not while flying away from it");
Expect(FlightRules.HeadingScore(20000f, 5f, 5f).HasValue, false, "A hovering player is not going anywhere");
Expect(FlightRules.HeadingScore(20000f, 3f, 80f) < FlightRules.HeadingScore(20000f, 15f, 80f), true, "The one straight ahead wins");
Expect(FlightRules.HeadingScore(10000f, 5f, 80f) < FlightRules.HeadingScore(60000f, 5f, 80f), true, "The nearer of two ahead wins");

StationFacts On(float distance) => new() { Distance = distance, Radius = 20000f };
void Phase(StationTracker tracker, StationFacts facts, float time, FlightPhase expected, string description) =>
    Expect(tracker.Update(facts, time) == expected, true, description);

var station = new StationTracker();
Phase(station, On(90000f) with { OnGround = true, AtBase = true }, 0f, FlightPhase.Ground, "Own task on the ground");
Phase(station, On(90000f) with { OnGround = true, AtBase = true }, 9f, FlightPhase.Ground, "Waiting on the ground");
Expect(station.Finished || station.Flown, false, "Waiting to take off does not finish a task");
Phase(station, On(90000f), 10f, FlightPhase.EnRoute, "Own task en route");
Phase(station, On(20000f), 11f, FlightPhase.Active, "Own task on station");
Phase(station, On(25000f), 12f, FlightPhase.Active, "Edge of station does not flicker");
Phase(station, On(31000f), 13f, FlightPhase.Active, "A brief excursion is allowed");
Phase(station, On(31000f), 29f, FlightPhase.Rtb, "Off station becomes RTB");
Phase(station, On(25000f), 30f, FlightPhase.Rtb, "RTB holds outside the station");
Phase(station, On(10000f), 31f, FlightPhase.Active, "Back on station resumes");
Phase(station, On(10000f) with { Homeward = true }, 32f, FlightPhase.Active, "Pointing home on CAP is just a racetrack");
Phase(station, On(10000f) with { Winchester = true }, 33f, FlightPhase.Rtb, "Winchester becomes RTB");
Phase(station, On(90000f) with { OnGround = true }, 34f, FlightPhase.Ground, "Down away from a base");
Phase(station, On(90000f) with { OnGround = true }, 44f, FlightPhase.Ground, "Still down away from a base");
Expect(station.Finished, false, "Landing in a field does not finish a task");
Phase(station, On(90000f) with { OnGround = true, AtBase = true }, 45f, FlightPhase.Ground, "Landed at a base");
Expect(station.Finished, false, "A touch-and-go does not finish a task");
Phase(station, On(90000f) with { OnGround = true, AtBase = true }, 47f, FlightPhase.Ground, "Stopped at a base");
Expect(station.Finished, true, "Landing after the mission finishes it");

StationFacts Escort(float distance) => new() { Distance = distance, Radius = 10000f, Following = true };
var escort = new StationTracker();
Phase(escort, Escort(30000f), 0f, FlightPhase.EnRoute, "Escort joining up");
Phase(escort, Escort(5000f), 1f, FlightPhase.Active, "Escort in place");
Phase(escort, Escort(40000f), 60f, FlightPhase.EnRoute, "An escort left behind is catching up, not going home");
Phase(escort, Escort(40000f), 90f, FlightPhase.EnRoute, "However long it takes");
Phase(escort, Escort(5000f) with { Winchester = true }, 91f, FlightPhase.Rtb, "Escort out of weapons");
Phase(escort, Escort(40000f) with { OnGround = true, AtBase = true }, 92f, FlightPhase.Ground, "Escort down");
Phase(escort, Escort(40000f) with { OnGround = true, AtBase = true }, 95f, FlightPhase.Ground, "Escort stopped");
Expect(escort.Finished, true, "Landing ends an escort, near its leader or not");
var wingman = new StationTracker();
Phase(wingman, On(float.MaxValue), 0f, FlightPhase.EnRoute, "Joined somebody without a destination yet");
Phase(wingman, On(5000f), 1f, FlightPhase.Active, "Wingman on station");
wingman.Redirect();
Phase(wingman, On(90000f), 2f, FlightPhase.EnRoute, "The leader picked somewhere far away");
Phase(wingman, On(90000f), 30f, FlightPhase.EnRoute, "Getting there is not leaving the station");
Expect(wingman.Flown, true, "It has still flown a mission");
StationFacts Attack(float distance) => new() { Distance = distance, Radius = 10000f, Attack = true };
var attack = new StationTracker();
Phase(attack, Attack(30000f) with { Engaged = true }, 0f, FlightPhase.EnRoute, "Strike en route");
Phase(attack, Attack(9000f) with { Engaged = true }, 1f, FlightPhase.Active, "Strike in weapon range");
Phase(attack, Attack(18000f) with { Engaged = true }, 40f, FlightPhase.Active, "Extending for another pass");
Phase(attack, Attack(18000f) with { Engaged = true }, 80f, FlightPhase.Active, "Another pass takes as long as it takes");
Phase(attack, Attack(9000f) with { Over = true }, 81f, FlightPhase.Active, "Destroying the targets is not going home");
Phase(attack, Attack(9000f) with { Over = true, Homeward = true }, 82f, FlightPhase.Active, "Nor is facing home close to them");
Phase(attack, Attack(12000f) with { Over = true, Homeward = true }, 83f, FlightPhase.Rtb, "Flying home from there is");
Phase(attack, Attack(12000f), 84f, FlightPhase.Rtb, "It stays RTB on a bend in the way");
Phase(attack, Attack(4000f), 85f, FlightPhase.Active, "Turning back to the target area resumes");
Phase(attack, Attack(4000f) with { Winchester = true }, 86f, FlightPhase.Rtb, "Out of weapons is RTB over the target too");
Phase(attack, Attack(4000f) with { Engaged = true }, 87f, FlightPhase.Active, "Rearmed and engaged");
Phase(attack, Attack(14000f), 88f, FlightPhase.Active, "A little out of weapon range");
Phase(attack, Attack(14000f), 120f, FlightPhase.Active, "However long");
Phase(attack, Attack(16000f), 121f, FlightPhase.Active, "Well out of weapon range");
Phase(attack, Attack(16000f), 137f, FlightPhase.Rtb, "For a while becomes RTB");
var rockets = new StationTracker();
Phase(rockets, Attack(4000f) with { Radius = 5000f }, 0f, FlightPhase.Active, "Short-range weapons in range");
Phase(rockets, Attack(9500f) with { Radius = 5000f, Homeward = true }, 1f, FlightPhase.Active, "Short-range weapons, turning around");
Phase(rockets, Attack(9500f) with { Radius = 5000f, Homeward = true }, 60f, FlightPhase.Active, "Close by is still there");
var late = new StationTracker();
Phase(late, Attack(40000f) with { Over = true }, 0f, FlightPhase.EnRoute, "The leader went home first: carrying on");
Phase(late, Attack(40000f) with { Over = true, Homeward = true }, 1f, FlightPhase.Rtb, "Or following them home");
var standoff = new StationTracker();
StationFacts far = Attack(50000f) with { Radius = 60000f };
Phase(standoff, far, 0f, FlightPhase.Active, "Long-range strike in range");
Phase(standoff, far with { Homeward = true }, 1f, FlightPhase.Rtb, "Turning home ends a long-range strike");
Phase(standoff, far, 2f, FlightPhase.Rtb, "It stays RTB while turning");
var early = new StationTracker();
Phase(early, Attack(30000f) with { Homeward = true }, 0f, FlightPhase.EnRoute, "Pointing home before the attack means nothing");

var ranges = new FlightFacts { SurfaceRange = 9000f, RadarRange = 40000f, AirRange = 30000f };
Near(FlightRules.StationRadius(FlightTask.Strike, ranges), 9000f, "Strike ignores air-to-air range");
Near(FlightRules.StationRadius(FlightTask.Sead, ranges), 40000f, "SEAD uses anti-radar range");
Near(FlightRules.StationRadius(FlightTask.Intercept, ranges), 30000f, "Intercept uses air-to-air range");
Near(FlightRules.StationRadius(FlightTask.Strike, new FlightFacts()), 5000f, "Attack radius has a floor");
Near(FlightRules.StationRadius(FlightTask.Cap, ranges), 20000f, "CAP keeps its area");
// Shared tasks, as one Task Board tells another.
FlightPhase?[] stages = { null, FlightPhase.Ground, FlightPhase.EnRoute, FlightPhase.Active, FlightPhase.Rtb };
foreach (FlightPhase? stage in stages)
{
    foreach (FlightTask shared in FlightRules.Settable)
    {
        string line = TaskMessage.Set(shared, -37504f, 26496f, stage);
        Expect(TaskMessage.TryParse(line, out var read) && read.Task == shared && read.X == -37500f && read.Z == 26500f
            && read.Leader == 0 && read.Phase == stage && !read.Ends, true, $"Round trip: {line}");
        Expect(line.Length <= TaskMessage.MaxLength, true, $"Short enough: {line}");
    }
    foreach (bool role in new[] { true, false })
    {
        string line = TaskMessage.Follow(role, 76561198000000001UL, stage);
        Expect(TaskMessage.TryParse(line, out var read) && read.Task == (role ? FlightTask.Escort : FlightTask.None)
            && read.Leader == 76561198000000001UL && read.Phase == stage && !read.Ends, true, $"Round trip: {line}");
    }
}
Expect(TaskMessage.TryParse(TaskMessage.Follow(true, 4294967295UL, null), out var aiLeader) && aiLeader.LeaderAircraft == 4294967295u
    && !aiLeader.Ends, true, "Escorting an AI aircraft");
Expect(TaskMessage.TryParse(TaskMessage.Follow(false, 76561198000000001UL, null), out var playerLeader)
    && playerLeader.LeaderAircraft == null, true, "A Steam ID is never taken for an aircraft");
Expect(TaskMessage.TryParse(TaskMessage.Clear, out var none) && none.LeaderAircraft == null, true, "Nor is nobody");
Expect(FlightRules.WithAirframe("KR-67 Ifrit", FlightRules.Joining(FlightTask.Cap, "an AI " + FlightRules.Nickname("FS-12 Revoker")))
    == "Ifrit joining CAP with an AI Revoker", true, "Chat line for joining the AI");
Expect(TaskMessage.TryParse(TaskMessage.Clear, out var cleared) && cleared.Ends, true, "Clearing ends the task");
Expect(TaskMessage.Set(FlightTask.Cap, 101f, 0f, null) == TaskMessage.Set(FlightTask.Cap, 99f, 0f, null), true, "The same place is the same message");
foreach (string bad in new[] { "", " ", "TB1", "TB1 ", "TB2 CLEAR", "TB1 CLEAR now", "TB1 SET", "TB1 SET Cap 0 0", "TB1 SET Rtb 0 0 Rtb", "TB1 SET None 0 0 -",
    "TB1 SET 5 0 0 -", "TB1 SET Cap NaN 0 -", "TB1 SET Cap 1e9 0 -", "TB1 SET Cap 2000000000 0 -", "TB1 SET Cap 0 0 2", "TB1 SET Cap 0 0 - -",
    "TB1 JOIN 0 -", "TB1 JOIN -5 -", "TB1 ESCORT Bob -", "TB1 JOIN 99999999999999999999 -", "TB1 LEAD 1 -", "[TASK] CAP Fd42", new string('x', 5000) })
    Expect(TaskMessage.TryParse(bad, out _), false, $"Refused: {bad[..Math.Min(40, bad.Length)]}");
Expect(FlightRules.Eta(60000f, 250f) == 4, true, "ETA in minutes");
Expect(FlightRules.Eta(0f, 250f) == 1, true, "ETA is at least a minute");
Expect(FlightRules.Eta(60000f, 0f).HasValue, false, "No ETA for an airframe without a speed");
Expect(FlightRules.Eta(13000f, FlightRules.CruiseSpeed(1060f)) == 1, true, "VT-7 just after take-off: a minute, not nine");
// Seen in play: a VT-7 with eight AGM-48s and four AAM-29s, listed as CAP while attacking a tank.
Expect(FlightRules.MainRole(0.5f, 0.64f, 0f) == (0f, 0.64f, 0f), true, "An AGM counts against the ground only");
Expect(FlightRules.MainRole(0f, 0f, 1f) == (0f, 0f, 1f), true, "An ARM counts against radars");
var vt7 = new FlightFacts { Human = true, Armed = true, AnyAmmo = true, SurfaceRole = 8 * 0.64f * 50f, AirRole = 4 * 0.94f * 160f,
    Target = TargetKind.Surface, TargetDistance = 2800f, WeaponRange = 8000f };
Expect(FlightRules.LikelyTask(vt7) == FlightTask.Strike, true, "AGMs with self-defence missiles are a strike");
Expect(FlightRules.Resolve(vt7).Task == FlightTask.Strike && !FlightRules.Resolve(vt7).Likely
    && FlightRules.Resolve(vt7).Phase == FlightPhase.Active, true, "And an active one with a tank in range");
Expect(FlightRules.LikelyTask(new FlightFacts { SurfaceRole = 240f, AirRole = 600f }) == FlightTask.Strike, true, "One nuclear bomb and four missiles");
Expect(FlightRules.LikelyTask(new FlightFacts { SurfaceRole = 200f, AirRole = 1200f }) == FlightTask.Strike, true, "Four small bombs outweigh eight missiles");
Expect(FlightRules.LikelyTask(new FlightFacts { SurfaceRole = 100f, AirRole = 1200f }) == FlightTask.Cap, true, "Two small bombs beside eight missiles do not");
Expect(FlightRules.LikelyTask(new FlightFacts { RadarRole = 180f, AirRole = 1200f }) == FlightTask.Sead, true, "One anti-radar missile does");
Expect(FlightRules.LikelyTask(new FlightFacts { AirRole = 1f }) == FlightTask.Cap, true, "Only air-to-air is CAP");
Near(FlightRules.ScrollTo(20f, 800f, 2000f), 1f, "List: the first row stays at the top");
Near(FlightRules.ScrollTo(1000f, 800f, 2000f), 0.5f, "List: a middle row is centred");
Near(FlightRules.ScrollTo(1990f, 800f, 2000f), 0f, "List: the last row stays at the bottom");
Near(FlightRules.ScrollTo(300f, 800f, 400f), 1f, "List: a short one does not scroll");
Near(FlightRules.CruiseSpeed(480f), 100f, "UH-90 cruise");
Near(FlightRules.SquareCentre(FlightRules.Square(-100f)), -5000f, "Guessed areas west of the origin");
Near(FlightRules.SquareCentre(FlightRules.Square(12345f)), 15000f, "Guessed areas are square centres");
Expect(FlightRules.GroupScore(10000f, 60f, false) < FlightRules.GroupScore(20000f, 0f, false), true, "Strikes: the nearest group, though not dead ahead");
Expect(FlightRules.GroupScore(3000f, 180f, false) < FlightRules.GroupScore(40000f, 0f, false), true, "Strikes: a very near one even when facing away");
Expect(FlightRules.GroupScore(20000f, 180f, false) > FlightRules.GroupScore(30000f, 0f, false), true, "Strikes: not one well behind");
Expect(FlightRules.GroupScore(21000f, 0f, true) < FlightRules.GroupScore(20000f, 0f, false), true, "Strikes: a guess does not flicker");
Expect(FlightRules.GroupSquare(-1f) == -1 && FlightRules.GroupSquare(3999f) == 0 && FlightRules.GroupSquare(4000f) == 1, true, "Group squares");
Expect(FlightRules.AreaScore(20000f, 0f, 3f, false) < FlightRules.AreaScore(60000f, 0f, 3f, false), true, "The nearer area");
Expect(FlightRules.AreaScore(40000f, 0f, 3f, false) < FlightRules.AreaScore(20000f, 170f, 3f, false), true, "Not one behind it");
// Seen in play: a transport 2 km short of a friendly airbase without hangars, shown going to open sea.
Expect(FlightRules.HeadingScore(2000f, 10f, 80f) < FlightRules.HeadingScore(15000f, 0f, 80f), true, "The dead airbase right in front");
Expect(FlightRules.AreaScore(2000f, 10f, 5f, false) < FlightRules.AreaScore(3000f, 130f, 1f, true), true, "Also when it is moving too slowly to tell");
Expect(FlightRules.AreaScore(30000f, 0f, 1f, false) < FlightRules.AreaScore(3000f, 170f, 1f, false), true, "Not back to the airbase it has just left");
Expect(FlightRules.AreaScore(22000f, 0f, 3f, true) < FlightRules.AreaScore(20000f, 0f, 3f, false), true, "A guess does not flicker");

foreach (FlightTask task in Enum.GetValues<FlightTask>())
{
    // Except for what is not chosen from the menu: going home, and escorting, which starts from a player.
    Expect(Array.IndexOf(FlightRules.Settable, task) >= 0,
        task is not (FlightTask.None or FlightTask.Rtb or FlightTask.Escort), $"Can be set: {task}");
    bool settable = TaskMessage.TryParse(TaskMessage.Set(task, 0f, 0f, null), out _);
    string text = FlightRules.Announcement(task, "Fd42");
    Expect(text != null, settable, $"Every task that can be set has a line of chat, and no other: {task}");
    Expect(text == null || text.EndsWith(" Fd42") && text.Length <= 128, true, $"Names the place: {text}");
}
foreach (FlightTask task in FlightRules.Settable)
    Expect(FlightRules.Joining(FlightRules.ForWingman(task), "[@1]").EndsWith(" with [@1]"), true, $"Joining names the mission: {task}");
// Places named after the airbase near them.
void Same(string got, string expected) => Expect(got == expected, true, $"\"{expected}\", got \"{got}\"");
foreach (var (east, north, listed, said) in new[] {
    (500f, -900f, "Maris Fd42", "Flying a strike on Maris Fd42"),
    (0f, 5000f, "N of Maris Fd42", "Flying a strike north of Maris Fd42"),
    (-4000f, 4000f, "NW of Maris Fd42", "Flying a strike north-west of Maris Fd42"),
    (4000f, 4500f, "NE of Maris Fd42", "Flying a strike north-east of Maris Fd42"),
    (5000f, 0f, "E of Maris Fd42", "Flying a strike east of Maris Fd42"),
    (3000f, -3000f, "SE of Maris Fd42", "Flying a strike south-east of Maris Fd42"),
    (100f, -9900f, "S of Maris Fd42", "Flying a strike south of Maris Fd42"),
    (-100f, -9900f, "S of Maris Fd42", "Flying a strike south of Maris Fd42"),
    (-3000f, -3000f, "SW of Maris Fd42", "Flying a strike south-west of Maris Fd42"),
    (-5000f, 100f, "W of Maris Fd42", "Flying a strike west of Maris Fd42"),
    (8000f, 8000f, "Fd42", "Flying a strike near Fd42") })
{
    Where where = Where.From("Fd42", "Maris", east, north, FlightTask.Strike);
    Same(FlightRules.Destination(where), listed);
    Same(FlightRules.Announcement(FlightTask.Strike, where), said);
}
Same(FlightRules.Destination(new Where("Fd42", "Maris")), "Maris Fd42");
Same(FlightRules.Destination(new Where("Fd42")), "Fd42");
Same(FlightRules.Destination(new Where(null)), "off the map");
Same(FlightRules.Announcement(FlightTask.Cap, new Where("Fd42", "Maris", "north-west")), "Flying CAP north-west of Maris Fd42");
Same(FlightRules.Announcement(FlightTask.Cap, new Where("Fd42", "Maris")), "Flying CAP around Maris Fd42");
Same(FlightRules.Announcement(FlightTask.Transport, new Where("Fd42", "Maris")), "Flying a transport to Maris Fd42");
Same(FlightRules.Announcement(FlightTask.Transport, new Where("Fd42", "Maris", "east")), "Flying a transport east of Maris Fd42");
Same(FlightRules.Announcement(FlightTask.Csar, new Where("Fd42", "Maris")), "Rescuing a downed pilot at Maris Fd42");
Same(FlightRules.Announcement(FlightTask.Csar, new Where("Fd42", "Maris", "east")), "Rescuing a downed pilot east of Maris Fd42");
Same(FlightRules.Shorten("Durgha Mountain"), "Durgha Mountai..");
Same(FlightRules.Shorten("Durgha M.."), "Durgha..");
Same(FlightRules.Shorten("a"), "a");
Same(FlightRules.Shorten(""), "");
// Long names go onto one more line, and are cut at the end of that: ten letters here on the first, twenty on the second.
foreach (var (text, wrapped) in new[] { ("Maris Fd42", "Maris Fd42"), ("", ""), ("SW of N18 Highway strip Kc146", "SW of N18\nHighway strip Kc146"),
    ("SW of N18 Highway strip, I7 Kc146", "SW of N18\nHighway strip, I7.."), ("International Fd42", "\nInternational Fd42"),
    ("A Llanfairpwllgwyngyllgogerych Fd42", "A\nLlanfairpwllgwyngy..") })
    Same(FlightRules.Wrap(text, (piece, line) => piece.Length <= (line == 0 ? 10 : 20)), wrapped);
Same(FlightRules.Wrap("abcdef gh", (_, _) => false), "\na..");
// A strike 1.5 km off is on the airbase; a CAP there is still to one side of it.
Same(FlightRules.Destination(Where.From("Fd42", "Maris", 0f, 1500f, FlightTask.Sead)), "Maris Fd42");
Same(FlightRules.Announcement(FlightTask.Sead, Where.From("Fd42", "Maris", 0f, 1500f, FlightTask.Sead)), "Going after air defences at Maris Fd42");
Same(FlightRules.Destination(Where.From("Fd42", "Maris", 0f, 1500f, FlightTask.Cap)), "N of Maris Fd42");
Same(FlightRules.Destination(Where.From("Fd42", "Maris", 0f, 300f, FlightTask.Cap)), "Maris Fd42");
Same(FlightRules.Destination(Where.From("Fd42", "Maris", 0f, 2100f, FlightTask.Strike)), "N of Maris Fd42");
Same(FlightRules.Destination(Where.From("Fd42", "Maris", 0f, 1500f, FlightTask.Transport)), "Maris Fd42");
foreach (FlightTask task in FlightRules.Settable)
    foreach (string side in new[] { null, "south-west" })
    {
        string said = FlightRules.WithAirframe("SFB-81 Darkreach", FlightRules.Announcement(task, new Where("Fd42", new string('x', 40), side)));
        Expect(said.Length <= 128 && !said.Contains("  "), true, $"Fits in one chat message: {said}");
    }
// Names are left whole.
foreach (string name in new[] { "Maris Airport", "Feldspar International Airport", "N18 Highway strip, I7", new string('x', 60), "" })
    Same(FlightRules.PlaceName(name), name);
Same(FlightRules.PlaceName("<b>Red Belt</b> [2] "), "bRed Belt/b 2");
Same(FlightRules.PlaceName(null), "");
Expect(FlightRules.Joining(FlightTask.Cap, "[@1]") == "Joining CAP with [@1]", true, "Joining CAP");
Expect(FlightRules.Joining(FlightTask.None, "[@1]") == "Joining [@1]", true, "Joining somebody with no known task");
// The SET TASK menu, with ratings from the game's own data.
string Menu(Load load) => string.Join(" ", Array.FindAll(FlightRules.Settable, t => load.Suits(t)));
Load Carrying(params (bool gun, float air, float surface, float radar, float missile)[] weapons)
{
    var load = new Load();
    foreach (var w in weapons) load.AddWeapon(w.gun, w.air, w.surface, w.radar, w.missile);
    return load;
}
var cannon = (true, 0.2f, 0.2f, 0f, 0f);
var doorGun = (true, 0.12f, 0.12f, 0f, 0f);
var aam = (false, 0.93f, 0f, 0f, 0.56f);
var agm = (false, 0.5f, 0.64f, 0f, 0f);
var arm = (false, 0f, 0f, 1f, 0f);
var laserTurret = (false, 0.01f, 0f, 0f, 0.2f);
void Offers(Load load, string tasks, string why) => Expect(Menu(load) == tasks, true, $"{why}: {Menu(load)}");
Offers(Carrying(cannon, aam), "Intercept Cap Recon", "Fighter");
Offers(Carrying(cannon, agm), "Strike Sead AntiShip Recon", "Ground attack, cannon aside");
Offers(Carrying(cannon, agm, aam), "Strike Sead AntiShip Intercept Cap Recon", "Both");
Offers(Carrying(cannon, arm), "Sead Recon", "Anti-radar missiles");
Offers(Carrying(cannon), "Strike Intercept Cap Recon", "Cannon only");
Offers(Carrying(), "Recon", "Nothing aboard");
Offers(Carrying(doorGun) with { Cargo = true }, "Strike Recon Transport", "Helicopter with troops and door guns");
Offers(Carrying(laserTurret) with { Radar = true }, "Awacs MissileDefence Recon", "C-75 with radar and laser");
Offers(new Load { CapDrones = true }, "DroneCap Recon", "C-75 with A2A drones");
Offers(new Load { StrikeDrones = true }, "DroneStrike Recon", "C-75 with A2G drones");
Offers(new Load { Jammer = true }, "Sead Recon", "Jammer");
foreach (var (airframe, line) in new[] { ("KR-67 Ifrit", "Ifrit joining CAP with [@1]"), ("SAH-46 Chicane", "Chicane joining CAP with [@1]"),
    ("T/A-30 Compass", "Compass joining CAP with [@1]"), ("Black Hawk", "Black Hawk joining CAP with [@1]"),
    ("Ifrit", "Ifrit joining CAP with [@1]"), ("", "Joining CAP with [@1]"), (null, "Joining CAP with [@1]") })
    Expect(FlightRules.WithAirframe(airframe, FlightRules.Joining(FlightTask.Cap, "[@1]")) == line, true, $"Airframe first: {airframe}");
Expect(FlightRules.WithAirframe("UH-90 Ibis", FlightRules.Announcement(FlightTask.Transport, "Fd42")) == "Ibis flying a transport to Fd42", true, "Airframe before your own task");
// Requests: read back as they were sent, and anything else refused.
foreach (FlightTask task in FlightRules.Settable)
{
    string text = RequestMessage.Ask(12, task, -37504f, 26496f);
    Expect(RequestMessage.TryParse(text, out RequestMessage ask) && ask.Topic == RequestTopic.Ask && ask.Number == 12 && ask.Task == task
        && ask.X == -37500f && ask.Z == 26500f, true, text);
    Expect(TaskMessage.TryParse(text, out _), false, "Not taken for a task: " + text);
}
Expect(RequestMessage.TryParse(RequestMessage.Help(3), out RequestMessage called) && called.Topic == RequestTopic.Help && called.Number == 3, true, "Help");
Expect(RequestMessage.TryParse(RequestMessage.On(76561197960265729, 4), out RequestMessage on) && on.Topic == RequestTopic.On
    && on.Owner == 76561197960265729 && on.Number == 4, true, "Joined a request");
foreach (bool escorted in new[] { true, false })
    Expect(RequestMessage.TryParse(RequestMessage.With(6, escorted), out RequestMessage with) && with.Topic == RequestTopic.With
        && with.Number == 6 && with.Escort == escorted, true, $"With me, escort {escorted}");
foreach (RequestTopic topic in new[] { RequestTopic.Done, RequestTopic.Over })
    Expect(RequestMessage.TryParse(RequestMessage.Complete(topic, 7), out RequestMessage ended) && ended.Topic == topic && ended.Number == 7, true, $"Complete: {topic}");
foreach (string wrong in new[] { "TB1 DONE 0", "TB1 DONE", "TB1 OVER x", "TB1 DONE 3 4", "TB1 OVER -3" })
    Expect(RequestMessage.TryParse(wrong, out _), false, "Refused: " + wrong);
Expect(RequestRules.Complete("RECON", new Where("Fd42")) == "RECON at Fd42 complete", true, "Complete, by its grid reference");
Expect(RequestRules.Complete("SEAD", new Where("Fd42", "Maris", "north")) == "SEAD north of Maris Fd42 complete", true, "Complete, near an airbase");
Expect(RequestRules.Complete("CSAR", new Where("")) == "CSAR complete", true, "Complete, off the grid");
Expect(UnitRules.Score(UnitSort.Aircraft, UnitSort.Aircraft, true, 8000f).HasValue, true, "An intercept goes on to the next one nearby");
Expect(UnitRules.Score(UnitSort.Aircraft, UnitSort.Aircraft, true, 8001f).HasValue, false, "But not across the map");
Expect(UnitRules.Score(UnitSort.Aircraft, UnitSort.Aircraft, true, 20000f, true).HasValue, true, "Unless its pilot selects one there");
foreach (RequestTopic topic in RequestMessage.Topics)
{
    Expect(RequestMessage.TryParse(RequestMessage.Nothing(topic), out RequestMessage empty) && empty.Topic == topic && empty.Number == 0, true, $"No {topic}");
    Expect(TaskMessage.TryParse(RequestMessage.Nothing(topic), out _), false, $"No {topic} is not a task");
}
foreach (string wrong in new[] { null, "", "TB1", "TB1 ASK", "TB1 ASK 0 Strike 0 0", "TB1 ASK -1 Strike 0 0", "TB1 ASK 1 Rtb 0 0", "TB1 ASK 1 0 0 0", "TB1 ASK 1 Strike 0",
    "TB1 ASK 1 Strike 9999999 0", "TB1 ASK 1 Strike 0 0 ", "TB1 HELP 0", "TB1 HELP 1 2", "TB1 HELP 99999999999", "TB1 ON 0 1", "TB1 ON 5", "TB1 ON 5 0", "TB2 HELP 1", "TB1 WITH 1", "TB1 WITH 0 Join", "TB1 WITH 1 Cap", "TB1 MORE 3 Vehicles 2", "TB1 MORE -", "TB1 OWN Cap Km40", "TB1 OWN -", TaskMessage.Clear })
    Expect(RequestMessage.TryParse(wrong, out _), false, "Refused: " + wrong);
var suggested = new List<ServerTask>();
Expect(ServerTask.TryParse("TB1 LIST 7\n3|Sead|12000|-4500|-|<b>Radar +3\n4|Later|1|2|-|x\n5|Intercept|10|20|88|Jet\n3|Cap|1|2|-|again\n6|Cap|1|2|-", suggested, out int revision)
    && revision == 7 && suggested.Count == 2 && suggested[0].Number == 3 && suggested[0].Task == FlightTask.Sead && suggested[0].X == 12000f && suggested[0].Unit == 0
    && suggested[0].Text == "(b)Radar +3" && suggested[1].Unit == 88, true, "A server's tasks, without what cannot be read");
Expect(ServerTask.TryParse("TB1 LIST 0", suggested, out revision) && revision == 0 && suggested.Count == 0, true, "A server with none");
foreach (string other in new[] { "TB1 SAME", "TB1 LIST", "TB1 LIST -1", "", null, new string('x', 1301) })
    Expect(ServerTask.TryParse(other, suggested, out _), false, "No list");
var asks = new ShareLink(RequestMessage.Nothing(RequestTopic.Ask));
Expect(asks.Due(RequestMessage.Nothing(RequestTopic.Ask), 0f), false, "Nothing asked, nothing to say");
Expect(asks.Due(RequestMessage.Help(1), 0f), true, "Something to say");
asks.Sent(RequestMessage.Help(1));
Expect(asks.Due(RequestMessage.Help(1), 1f), false, "Said once");
Expect(asks.Due(RequestMessage.Nothing(RequestTopic.Ask), 1f), true, "Then that it is over");
asks.Sent(RequestMessage.Nothing(RequestTopic.Ask));
Expect(asks.Due(RequestMessage.Nothing(RequestTopic.Ask), 2f), false, "Also once");
asks = new ShareLink(RequestMessage.Nothing(RequestTopic.Help));
asks.Heard();
asks.Sent(RequestMessage.Help(2));
asks.Failed(10f);
Expect(asks.Due(RequestMessage.Nothing(RequestTopic.Help), 11f), false, "The connection breaks: wait");
Expect(asks.Due(RequestMessage.Nothing(RequestTopic.Help), 10f + ShareLink.FirstRetry), true, "Whoever has Task Board hears that a call is over even so");
asks = new ShareLink(RequestMessage.Nothing(RequestTopic.Help));
asks.Sent(RequestMessage.Help(2));
asks.Failed(10f);
Expect(asks.Due(RequestMessage.Nothing(RequestTopic.Help), 100f), false, "Never got through: nothing to end");

Expect(RequestRules.Expired(true, false, 179f) || !RequestRules.Expired(true, true, 180f), false, "Help lasts three minutes, joined or not");
Expect(RequestRules.Expired(false, false, 299f) || !RequestRules.Expired(false, false, 300f) || RequestRules.Expired(false, true, 9000f), false, "A request lasts until 5 minutes with nobody on it");
Expect(RequestRules.Rank(true, false) < RequestRules.Rank(false, false) && RequestRules.Rank(false, false) < RequestRules.Rank(true, true)
    && RequestRules.Rank(true, true) < RequestRules.Rank(false, true), true, "Unassigned first, help before the rest");
Expect(RequestRules.Rank(false, true) < RequestRules.Rank(false, false, true), true, "All that players ask for before what the server suggests");
Expect(string.Join(" ", new[] { FlightTask.Transport, FlightTask.Csar, FlightTask.Strike, FlightTask.Sead, FlightTask.Recon }.OrderBy(RequestRules.Step)) == "Recon Sead Strike Csar Transport", true, "The order of the parts");
Expect(FlightRules.ZoomToFit(4f, 600f, 800f) == 4f, true, "Both in view: the zoom stays");
Expect(FlightRules.ZoomToFit(4f, 1200f, 800f) == 2f, true, "Zoomed out until both fit");
Expect(FlightRules.ZoomToFit(2f, 1500f, 800f) == 1f, true, "No further than the map goes");
Expect(FlightRules.ZoomToFit(2f, 1601f, 800f).HasValue, false, "Too far apart to show both");
Expect(RequestRules.Similar(FlightTask.Cap, null, FlightTask.Cap, null, 10000f), true, "The same task close by");
Expect(RequestRules.Similar(FlightTask.Cap, null, FlightTask.Cap, null, 10001f), false, "Further off");
Expect(RequestRules.Similar(FlightTask.Cap, "Maris", FlightTask.Cap, "Maris", 18000f), true, "Either side of an airbase");
Expect(RequestRules.Similar(FlightTask.Cap, "Maris", FlightTask.Strike, "Maris", 0f), false, "Another task");
Expect(RequestRules.Similar(FlightTask.Cap, null, FlightTask.Intercept, null, 10000f) && RequestRules.Similar(FlightTask.Intercept, null, FlightTask.Cap, null, 10000f), true, "CAP and an intercept in the same area");
Expect(RequestRules.Similar(FlightTask.Cap, null, FlightTask.Intercept, null, 10001f), false, "An intercept elsewhere");
Expect(RequestRules.SameJob(FlightTask.Cap, FlightTask.DroneCap) || RequestRules.SameJob(FlightTask.Strike, FlightTask.Intercept)
    || RequestRules.SameJob(FlightTask.Sead, FlightTask.DroneStrike) || RequestRules.SameJob(FlightTask.Sead, FlightTask.Cap), false, "Only those pairs");
Expect(RequestRules.Similar(FlightTask.Strike, null, FlightTask.Sead, null, 10000f) && RequestRules.Similar(FlightTask.Sead, null, FlightTask.Strike, null, 10000f), true, "A strike and SEAD in the same area");
Expect(RequestRules.SameJob(FlightTask.Strike, FlightTask.AntiShip) && RequestRules.SameJob(FlightTask.AntiShip, FlightTask.Strike), true, "A strike that turns out to be on a ship is still one");
Expect(FlightRules.IsOnShips(TargetKind.Ship, false) && FlightRules.IsOnShips(TargetKind.None, true) && FlightRules.IsOnShips(TargetKind.Air, true), true, "On ships from the first one selected");
Expect(FlightRules.IsOnShips(TargetKind.None, false) || FlightRules.IsOnShips(TargetKind.Air, false) || FlightRules.IsOnShips(TargetKind.Surface, true) || FlightRules.IsOnShips(TargetKind.Radar, true), false, "An ordinary strike");
Expect(RequestRules.Similar(FlightTask.Strike, null, FlightTask.Sead, null, 10001f), false, "A strike elsewhere");
foreach (FlightTask task in FlightRules.Settable)
    Expect(RequestRules.CountsAsJoined(task), task is FlightTask.Cap or FlightTask.Intercept or FlightTask.Transport, $"{task} near a request");
Same(RequestRules.HelpLine(new Where("Fd42", "Maris Airport", "north")), "I need help north of Maris Airport Fd42!");
Same(RequestRules.HelpLine(new Where("Fd42", "Maris Airport")), "I need help near Maris Airport Fd42!");
Same(RequestRules.HelpLine(new Where("Fd42")), "I need help near Fd42!");
Same(RequestRules.HelpLine(new Where(null)), "I need help!");
Same(RequestRules.AskLine(FlightTask.Strike, new Where("Fd42", "Maris Airport")), "Requesting a strike on Maris Airport Fd42");
Same(RequestRules.AskLine(FlightTask.Cap, new Where("Fd42", "Maris Airport", "north-west")), "Requesting CAP north-west of Maris Airport Fd42");
Same(RequestRules.AskLine(FlightTask.Transport, new Where("Fd42")), "Requesting a transport to Fd42");
Same(RequestRules.AskLine(FlightTask.Sead, new Where("Fd42")), "Requesting SEAD near Fd42");
Same(RequestRules.AskLine(FlightTask.Cap, new Where("Fd42", "Maris Airport", "north"), 2), "Requesting CAP north of Maris Airport Fd42 (2 already on it)");
Same(RequestRules.WithLine(true, FlightTask.Transport, new Where("Fd42", "Maris Airport", "north"), 0), "Requesting an escort for a transport north of Maris Airport Fd42");
Same(RequestRules.WithLine(true, FlightTask.None, new Where("Fd42"), 0), "Requesting an escort near Fd42");
Same(RequestRules.WithLine(false, FlightTask.Cap, new Where("Fd42", "Maris Airport", "north"), 1), "Looking for wingmen for CAP north of Maris Airport Fd42 (1 already on it)");
Same(RequestRules.WithLine(false, FlightTask.Strike, new Where("Fd42", "Maris Airport"), 0), "Looking for wingmen for a strike near Maris Airport Fd42");
Same(RequestRules.WithLine(false, FlightTask.None, new Where("Fd42"), 0), "Looking for wingmen near Fd42");
Same(RequestRules.AskLine(FlightTask.Strike, new Where("Fd42"), 1), "Requesting a strike near Fd42 (1 already on it)");
foreach (FlightTask task in FlightRules.Settable)
    Expect(RequestRules.AskLine(task, new Where("Fd42")).Contains("support"), false, $"{task} has a line of its own");

// The outline is two pixels outside the marker at any size, with a line as thick as the marker's own.
foreach (float size in new[] { 13.5f, 30f, 60f, 128f })
{
    (float inner, float outer) = OutlineShape.Of(size, false, 2f);
    Near(inner, size * 28.9f / 128f + 2f, $"Triangle {size}, two pixels out");
    Near(outer - inner, Math.Max(1f, size * 5f / 128f), $"Triangle {size}, as thick as the marker's");
    Near(OutlineShape.Of(size, true, 2f).inner, size / 2f + 2f, $"Box {size}, two pixels out");
}
Near(OutlineShape.Gap(1080f), 2f, "Two pixels at 1080p");
Near(OutlineShape.Gap(1440f), 2f, "And at 1440p");
Near(OutlineShape.Gap(2160f), 3f, "Three at 4K");

var link = new ShareLink();
Expect(link.Due(TaskMessage.Clear, 0f), false, "Nothing to share at first");
Expect(link.Due("A", 1f), true, "A task is sent at once");
link.Sent("A");
Expect(link.Due("A", 100f), false, "An unchanged task is never repeated");
Expect(link.Due("B", 101f), true, "A change is");
link.Failed(101f);
Expect(link.Due("B", 120f), false, "No answer: wait before trying again");
Expect(link.Due("B", 131f), true, "Then try again");
Expect(link.Due(TaskMessage.Clear, 131f), false, "Never got through: nothing to clear");
link.Failed(131f);
Expect(link.Due("B", 180f), false, "Wait longer each time");
Expect(link.Due("B", 191f), true, "And try again");
for (int i = 0; i < 20; i++) link.Failed(1000f);
Expect(link.Due("B", 1299f), false, "Seldom in the end");
Expect(link.Due("B", 1300f), true, "But never give up: they may only be loading");
link.Heard();
Expect(link.Due("B", 1001f), true, "Hearing from them means trying at once");
link.Sent("B");
Expect(link.Due(TaskMessage.Clear, 1002f), true, "Clearing a shared task is told too");
link.Sent(TaskMessage.Clear);
Expect(link.Due(TaskMessage.Clear, 1003f), false, "Once");
var hello = new ShareLink();
Expect(hello.Due(TaskMessage.Clear, 0f, true), true, "A hello goes out without a task");
hello.Sent(TaskMessage.Clear);
Expect(hello.Due(TaskMessage.Clear, 1f, true), false, "One hello");
hello.Heard();
Expect(hello.Due(TaskMessage.Clear, 2f, false), false, "No hello while not sharing");
Expect(hello.Due(TaskMessage.Clear, 2f, true), true, "Answered the first time they are heard");
hello.Sent(TaskMessage.Clear);
hello.Heard();
Expect(hello.Due(TaskMessage.Clear, 3f, true), false, "But only the first time");
Expect(hello.Due("A", 3f, true), true, "A task after a hello");
hello.Sent("A");
Expect(hello.Due("A", 4f, true), false, "Not repeated");
Expect(hello.Due(TaskMessage.Clear, 4f, false), true, "Sharing turned off: the task is cleared");
var cut = new ShareLink();
cut.Sent("A");
cut.Heard();
Expect(cut.Due(TaskMessage.Clear, 0f, false), true, "Cleared even if first heard from just before");
// Two of them, talking until neither has anything left to say.
var (one, two) = (new ShareLink(), new ShareLink());
int said2 = 0;
for (float now = 0f; now < 20f; now++)
    foreach (var (from, to) in new[] { (one, two), (two, one) })
        if (from.Due(TaskMessage.Clear, now, true)) { from.Sent(TaskMessage.Clear); to.Heard(); said2++; }
Expect(said2 is >= 2 and <= 4, true, $"Two hellos end: {said2}");

// Tasks about a unit.
foreach (UnitSort sort in Enum.GetValues<UnitSort>())
{
    Expect(UnitRules.Tasks(sort).Length > 0, sort != UnitSort.None, $"Something to do about {sort}");
    foreach (FlightTask task in UnitRules.Tasks(sort))
    {
        Expect(UnitRules.Fits(task, sort), true, $"{task} fits {sort}");
        Expect(FlightRules.Settable.Contains(task), true, $"{task} can be set");
        if (sort is UnitSort.OwnShip or UnitSort.Pilot) continue;
        string line = UnitRules.Announcement(task, "Piledriver", new Where("Fd42"));
        Expect(line != null && line.EndsWith(" enemy Piledriver near Fd42") && line.Length <= TaskMessage.MaxLength, true, $"Chat for {task}: {line}");
        string asked = UnitRules.AskLine(task, "Piledriver", new Where("Fd42"), 2);
        Expect(asked != null && asked.StartsWith("Requesting ") && asked.EndsWith(" enemy Piledriver near Fd42 (2 already on it)"), true, $"Request for {task}: {asked}");
    }
}
foreach (var (unit, antiAir, antiSurface, defence) in new[] { ("Hexhound SAM", 0.5f, 0f, true), ("AeroSentry SPAAG", 0.72f, 0.1f, true), ("LCV25 AA", 0.5f, 0.25f, true),
    ("23mm AAA", 0.55f, 0.18f, true), ("Linebreaker IFV", 0.46f, 0.54f, false), ("Linebreaker APC", 0.38f, 0.36f, false), ("Type-12 MBT", 0.2f, 0.7f, false), ("Refinery", 0f, 0f, false) })
    Expect(UnitRules.IsAirDefence(antiAir, antiSurface), defence, $"SEAD for {unit}");
Expect(UnitRules.Fits(FlightTask.Intercept, UnitSort.Nuke), true, "A nuclear missile can be intercepted");
Expect(UnitRules.Fits(FlightTask.Strike, UnitSort.Nuke), false, "But not struck");
Expect(UnitRules.Fits(FlightTask.Intercept, UnitSort.Ship), false, "No intercept of a ship");
Expect(UnitRules.Announcement(FlightTask.Cap, "Piledriver", new Where("Fd42")) == null, true, "CAP is around a place");
Expect(UnitRules.Score(UnitSort.Nuke, UnitSort.Nuke, true, 20000f) < UnitRules.Score(UnitSort.Nuke, UnitSort.Nuke, false, 100f), true, "The same type first");
Expect(UnitRules.Score(UnitSort.Nuke, UnitSort.Nuke, true, 100f) < UnitRules.Score(UnitSort.Nuke, UnitSort.Nuke, true, 200f), true, "Then the closest");
Expect(UnitRules.Score(UnitSort.Nuke, UnitSort.Nuke, false, 100f).HasValue, true, "Any other nuclear missile will do");
Expect(UnitRules.Score(UnitSort.Missile, UnitSort.Missile, false, 100f).HasValue, false, "Not any other missile");
Expect(UnitRules.Score(UnitSort.Nuke, UnitSort.Missile, false, 100f).HasValue, false, "Not from a nuclear missile to another kind");
Expect(UnitRules.Score(UnitSort.Nuke, UnitSort.Nuke, true, 30001f).HasValue, false, "Not too far off");
Expect(UnitRules.Score(UnitSort.Radar, UnitSort.Radar, true, 3000f).HasValue, true, "SEAD goes on to the next one at the site");
Expect(UnitRules.Score(UnitSort.Radar, UnitSort.Radar, true, 3001f).HasValue, false, "But not to another site");
Expect(UnitRules.Score(UnitSort.Radar, UnitSort.Radar, true, 10000f, true).HasValue, true, "Unless its pilot selects one there");
Expect(RequestMessage.TryParse(RequestMessage.Unit(uint.MaxValue), out RequestMessage unitOf) && unitOf.Topic == RequestTopic.Unit && unitOf.UnitId == uint.MaxValue, true, "The unit of a task");
Expect(RequestMessage.TryParse(RequestMessage.Mark(3, 4182), out RequestMessage mark) && mark.Topic == RequestTopic.Mark && mark.Number == 3 && mark.UnitId == 4182, true, "The unit of a request");
Expect(TaskMessage.TryParse(RequestMessage.Unit(4182), out _), false, "Which is not a task");
foreach (string wrong in new[] { "TB1 UNIT 0", "TB1 UNIT -1", "TB1 UNIT 4294967296", "TB1 UNIT", "TB1 MARK 3", "TB1 MARK 0 5", "TB1 MARK 3 0", "TB1 UNIT 5 5" })
    Expect(RequestMessage.TryParse(wrong, out _), false, "Refused: " + wrong);
// What a transport is asked to bring.
foreach (Delivery delivery in Deliveries.All)
{
    Expect(Deliveries.For(false).Contains(delivery) != Deliveries.For(true).Contains(delivery), true, $"{delivery} on land or at sea");
    Expect(Deliveries.Name(delivery) is { Length: > 0 and <= 14 }, true, $"{delivery} has a short name");
    Expect(RequestMessage.TryParse(RequestMessage.Load(3, delivery), out RequestMessage load) && load.Topic == RequestTopic.Load && load.Number == 3 && load.Delivery == delivery, true, $"Told of {delivery}");
}
foreach (Delivery delivery in Deliveries.All)
    Expect(RequestMessage.TryParse(RequestMessage.Bring(delivery), out RequestMessage bring) && bring.Topic == RequestTopic.Bring && bring.Delivery == delivery, true, $"Own transport is for {delivery}");
foreach (string wrong in new[] { "TB1 BRING", "TB1 BRING None", "TB1 BRING 1", "TB1 BRING Capture 2" })
    Expect(RequestMessage.TryParse(wrong, out _), false, "Refused: " + wrong);
Expect(FlightRules.WithAirframe("UH-90 Ibis", Deliveries.Announcement(Delivery.NavalResupply, new Where("Fd42"))) == "Ibis flying naval supplies to Fd42", true, "Own delivery in chat");
Same(Deliveries.AskLine(Delivery.AirDefence, new Where("Fd42", "Maris"), 0), "Requesting AA units to Maris Fd42");
Expect(Deliveries.Announcement(Delivery.None, new Where("Fd42")) == null, true, "A plain transport has its own line");
Expect(Deliveries.BringsTroops(12f) && Deliveries.BringsTroops(4f), true, "An APC and a recon truck can take a base");
Expect(Deliveries.BringsTroops(3f), false, "A SAM or a tank is not brought for that");
Expect(string.Join(" ", Deliveries.For(true)) == "NavalResupply", true, "Only ships at sea");
Expect(Deliveries.Name(Delivery.None) == null && Deliveries.AskLine(Delivery.None, new Where("Fd42"), 0) == null, true, "None is a plain transport");
Expect(Deliveries.AskLine(Delivery.Capture, new Where("Fd42"), 0) == "Requesting troops to capture the base near Fd42", true, "Capture by grid");
Expect(Deliveries.AskLine(Delivery.Repair, new Where("Fd42"), 1) == "Requesting a repair vehicle to Fd42 (1 already on it)", true, "Repair by grid");
foreach (string wrong in new[] { "TB1 LOAD 3", "TB1 LOAD 3 None", "TB1 LOAD 3 1", "TB1 LOAD 0 Capture", "TB1 LOAD 3 capture" })
    Expect(RequestMessage.TryParse(wrong, out _), false, "Refused: " + wrong);
// What a server's own words say a transport is for.
foreach ((string words, bool ship, Delivery kind) in new[] { ("Capture The Ice Shelf, I3", false, Delivery.Capture), ("Repairs at N18 Highway strip, I7", false, Delivery.Repair), ("RESUPPLY Maris", false, Delivery.Resupply), ("Needs supplies", true, Delivery.NavalResupply),
    ("Naval resupply", false, Delivery.NavalResupply), ("Repair 40%", false, Delivery.Repair), ("Bring air defences", false, Delivery.AirDefence),
    ("Capture Supply Depot", false, Delivery.Capture), ("Resupply the captured base", false, Delivery.Resupply), ("Maris", false, Delivery.None), ("", false, Delivery.None), (null, true, Delivery.None) })
    Expect(Deliveries.In(words, ship) == kind, true, $"\"{words}\" is for {kind}");
Same(Deliveries.Rest("Capture The Ice Shelf, I3", "Murani Airbase"), "The Ice Shelf, I3");
Same(Deliveries.Rest("Capture Tyrzo Airbase", "Tyrzo Airbase"), "");
Same(Deliveries.Rest("Repairs at N18 Highway strip, I7", "N18 Highway strip, I7"), "");
Same(Deliveries.Rest("Capture Tyrzo Airbase", null), "Tyrzo Airbase");
Same(Deliveries.Rest("2 trucks needed", "Maris"), "2 trucks needed");
// What is wrapped into one request.
Where maris = new Where("Fd42", "Maris"), besideMaris = new Where("Fd43", "Maris", "south-east"), noBase = new Where("Fd42");
Expect(RequestRules.Together(FlightTask.Strike, noBase, FlightTask.Transport, noBase, 2000f), true, "Anything at the same spot");
Expect(RequestRules.Together(FlightTask.Transport, maris, FlightTask.Transport, maris, 3900f), true, "Deliveries to both ends of an airbase");
Expect(RequestRules.Together(FlightTask.Transport, maris, FlightTask.Transport, besideMaris, 3900f), false, "A base of its own beside it");
Expect(RequestRules.Together(FlightTask.Transport, noBase, FlightTask.Transport, noBase, 2001f), false, "No airbase known there");
Expect(RequestRules.Together(FlightTask.Strike, maris, FlightTask.Transport, maris, 2001f), false, "A strike at the other end");
// Requests beyond the first.
foreach (RequestTopic topic in new[] { RequestTopic.Second, RequestTopic.Third })
{
    foreach (FlightTask task in FlightRules.Settable)
        foreach (uint about in new uint[] { 0, uint.MaxValue })
        {
            Delivery bring = task == FlightTask.Transport ? Delivery.NavalResupply : Delivery.None;
            string text = RequestMessage.More(topic, int.MaxValue, task, -37504f, 26496f, about, bring);
            Expect(RequestMessage.TryParse(text, out RequestMessage more) && more.Topic == topic && more.Number == int.MaxValue && more.Task == task
                && more.X == -37500f && more.Z == 26500f && more.UnitId == about && more.Delivery == bring && text.Length <= TaskMessage.MaxLength, true, text);
            Expect(TaskMessage.TryParse(text, out _), false, "Not taken for a task: " + text);
        }
    foreach (bool escorted in new[] { true, false })
        Expect(RequestMessage.TryParse(RequestMessage.More(topic, 6, escorted), out RequestMessage more) && more.Topic == topic && more.Number == 6
            && more.Escort == escorted && more.Task == FlightTask.None, true, $"{topic} with me, escort {escorted}");
}
foreach (string wrong in new[] { "TB1 SECOND", "TB1 SECOND 0 Join", "TB1 SECOND 1 Cap", "TB1 THIRD 1 Strike 0 0", "TB1 THIRD 1 Strike 0 0 0 -", "TB1 THIRD 1 Strike 0 0 - Capture",
    "TB1 THIRD 1 Transport 0 0 - None", "TB1 THIRD 1 Rtb 0 0 - -", "TB1 SECOND 1 Strike 0 0 - - -", "TB1 FOURTH 1 Join" })
    Expect(RequestMessage.TryParse(wrong, out _), false, "Refused: " + wrong);
// Looking at the task: right, up and ahead of the pilot.
foreach (var (right, up, ahead, pan, tilt) in new[] { (0f, 0f, 1f, 0f, 0f), (1f, 0f, 0f, 90f, 0f), (-1f, 0f, 1f, -45f, 0f), (0f, -1f, 1f, 0f, 45f),
    (0f, 1f, 1f, 0f, -45f), (0f, 1f, 0f, 0f, -65f), (0f, -1f, 0f, 0f, 45f), (0.01f, 0f, -1f, 165f, 0f), (-0.01f, 0f, -1f, -165f, 0f), (0f, 0f, 0f, 0f, 0f) })
{
    var look = UnitRules.Look(right, up, ahead);
    Near(look.pan, pan, $"Pan to {right} {up} {ahead}");
    Near(look.tilt, tilt, $"Tilt to {right} {up} {ahead}");
}
foreach (FlightTask task in FlightRules.Settable)
    Expect(UnitRules.InAir(task), task is FlightTask.Intercept or FlightTask.Cap or FlightTask.DroneCap or FlightTask.Awacs or FlightTask.MissileDefence, $"{task} in the air or on the ground");
Expect(UnitRules.InAir(FlightTask.Rtb), false, "Home is on the ground");
Near(UnitRules.MarkerStrength(0f), 0f, "Gone when looked straight at");
Near(UnitRules.MarkerStrength(0.05f), 0f, "And close to it");
Near(UnitRules.MarkerStrength(0.085f), 0.5f, "Fades");
Near(UnitRules.MarkerStrength(0.5f), 1f, "There otherwise");
Near(OutlineShape.Cut(100f, false, 2f), 170f, "The top tenth of a triangle");
Near(OutlineShape.Cut(100f, true, 2f), 80f, "The top tenth of a box");
Near(OutlineShape.Cut(10f, false, 2f), 16f, "Four pixels at least");
// Leaders and those after them.
ulong[] six = { 76561197960265729, 76561197960265730, 76561197960265731, 76561197960265732, 76561197960265733, 76561197960265734 };
Expect(RequestMessage.TryParse(RequestMessage.Heirs(six), out RequestMessage after) && after.Topic == RequestTopic.Heirs && after.Players.SequenceEqual(six), true, "Six in line");
Expect(RequestMessage.Heirs(new ulong[0]) == RequestMessage.Nothing(RequestTopic.Heirs), true, "Nobody in line");
Expect(RequestMessage.TryParse(RequestMessage.Lead(six[0]), out RequestMessage handed) && handed.Topic == RequestTopic.Lead && handed.Owner == six[0], true, "Handed over");
foreach (string wrong in new[] { "TB1 HEIRS", "TB1 HEIRS 0", "TB1 HEIRS 5 x", "TB1 HEIRS 1 2 3 4 5 6 7", "TB1 LEAD", "TB1 LEAD 0", "TB1 LEAD 1 2", "TB1 LEAD -1" })
    Expect(RequestMessage.TryParse(wrong, out _), false, "Refused: " + wrong);
var joiners = new JoinOrder();
void InLine(string expected, string name) => Expect(string.Join(" ", joiners.Present()) == expected, true, name);
joiners.Update(new ulong[] { 5 });
joiners.Update(new ulong[] { 3, 5 });
joiners.Update(new ulong[] { 9, 3, 5 });
InLine("5 3 9", "In the order they joined");
joiners.Update(new ulong[] { 9, 3 });
joiners.Update(new ulong[] { 5, 9, 3 });
InLine("3 9 5", "Coming back is joining last");
joiners.Seed(new ulong[] { 3, 9, 5 }, 3);
InLine("", "Nobody follows the new leader yet");
joiners.Update(new ulong[] { 5 });
InLine("5", "One of them does");
joiners.Update(new ulong[] { 5, 9, 7 });
InLine("9 5 7", "Places are kept under the new leader");
joiners.Update(new ulong[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 });
Expect(joiners.Present().Count == JoinOrder.Most, true, "As many as one message holds");
Near(OutlineShape.Tick(1080f).height, 16f, "The line above a targeted enemy is small");
Near(OutlineShape.ShotAt(0f, 20f, 16f, 2f), 0f, "The rung is at the bottom when it hits");
Near(OutlineShape.ShotAt(10f, 20f, 16f, 2f), 7f, "Half way with half the time left");
Near(OutlineShape.ShotAt(90f, 20f, 16f, 2f) + 2f, 16f, "A long shot waits at the top, inside the lines");
Near(OutlineShape.SecondsToHit(3000f, 600f, 30f) ?? -1f, 5f, "Time to the hit");
Expect(OutlineShape.SecondsToHit(3000f, 0f, 30f).HasValue || OutlineShape.SecondsToHit(3000f, -200f, 30f).HasValue, false, "No time for a miss");
Near(OutlineShape.ShotAt(OutlineShape.SecondsToHit(3000f, -200f, 1f) ?? 0f, 40f, 16f, 2f), 14f, "At the top while it still turns towards its target");
Near(OutlineShape.FlightTime(6000f, 0f, 200f, 200f, 0f) ?? -1f, 30f, "A bomb keeps the speed it is dropped at");
Near(OutlineShape.FlightTime(12000f, 0f, 200f, 1000f, 10f) ?? -1f, 16f, "Six kilometres while the motor burns, and six at full speed");
Near(OutlineShape.FlightTime(6000f, 0f, 200f, 1000f, 10f) ?? -1f, 10f, "Just as the motor stops");
Near(OutlineShape.FlightTime(2000f, 0f, 200f, 1000f, 10f) ?? -1f, 5f, "While the motor burns");
Expect(OutlineShape.FlightTime(12000f, 300f, 200f, 1000f, 10f) < OutlineShape.FlightTime(12000f, 0f, 200f, 1000f, 10f), true, "Sooner when the target comes closer");
Expect(OutlineShape.FlightTime(12000f, -400f, 200f, 300f, 5f).HasValue, false, "Never when the target is faster");
Near(OutlineShape.Above(100f, 2f), 52f, "The task's icon starts just above a marker");

// Pings
foreach (PingType type in Enum.GetValues<PingType>())
{
    foreach (uint unit in new[] { 0u, 1234u, uint.MaxValue })
    {
        string line = TaskMessage.SetPing(type, -37504f, 26496f, unit);
        Expect(TaskMessage.TryParse(line, out var ping) && ping.Ping == type && ping.X == -37500f && ping.Z == 26500f && ping.Unit == unit
            && !ping.Ends && ping.Task == FlightTask.None && ping.Leader == 0, true, $"Round trip: {line}");
        Expect(RequestMessage.TryParse(line, out _), false, $"Not a request: {line}");
    }
    Expect(PingRules.Announcement(type, new Where("Fd42")).EndsWith(" Fd42"), true, $"Names the place: {type}");
}
Expect(TaskMessage.SetPing(PingType.Enemy, -37500f, 26500f, 0) == "TB1 PING Enemy -37500 26500 -", true, "As the server expects a ping");
Expect(TaskMessage.TryParse(TaskMessage.Set(FlightTask.Cap, 0f, 0f, null), out var noPing) && noPing.Ping == null, true, "A task is not a ping");
foreach (string bad in new[] { "TB1 PING", "TB1 PING Enemy 0 0", "TB1 PING Enemy 0 0 0", "TB1 PING Enemy 0 0 -1", "TB1 PING Enemy 0 0 4294967296", "TB1 PING Enemy 0 0 EnRoute",
    "TB1 PING Enemy NaN 0 -", "TB1 PING Enemy 0 2000000000 -", "TB1 PING Enemy 0 0 - -", "TB2 PING Enemy 0 0 -" })
    Expect(TaskMessage.TryParse(bad, out _), false, $"Refused: {bad}");
Expect(TaskMessage.TryParse("TB1 PING Fuel 0 0 -", out var later) && later.Ping == PingType.Ping, true, "An unknown kind of ping is a plain one");
Expect(TaskMessage.TryParse(TaskMessage.NoPing, out _) || RequestMessage.TryParse(TaskMessage.NoPing, out _), false, "No ping any more is neither a task nor a request");
Expect(PingRules.Label("ENEMY", null, "FF0000") == "<color=#FF0000>ENEMY</color>", true, "Your own marker needs no name");
Expect(PingRules.Label("DEFEND", "<b>{1}", "FF0000") == "<color=#FF0000>DEFEND</color> (b)(1)", true, "A pilot's name can't format a marker");
Same(PingRules.Announcement(PingType.Enemy, new Where("Fd42")), "Enemy at Fd42");
Same(PingRules.Announcement(PingType.Enemy, new Where("Fd42", "Maris Airport")), "Enemy at Maris Airport Fd42");
Same(PingRules.Announcement(PingType.Enemy, new Where("Fd42", "Maris Airport", "north-west")), "Enemy north-west of Maris Airport Fd42");
Same(PingRules.Announcement(PingType.Defend, new Where("Fd42", "Maris Airport")), "Defend Maris Airport Fd42");
Expect(PingRules.Until(true, 100f, 300f, 300f) == 190f, true, "Lost early: a minute and a half more");
Expect(PingRules.Until(false, 120f, 300f, 190f) == 300f, true, "Found again: the full time");
Expect(PingRules.Until(true, 280f, 300f, 300f) == 370f, true, "Lost late");
Expect(PingRules.Until(false, 330f, 300f, 370f) == 370f, true, "Found after its time: not cut short");
Expect(PingRules.Until(true, 350f, 300f, 370f) == 390f, true, "Coming and going does not keep it alive");

// The developer pages in docs/dev.
Same(System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Pages.At("docs/dev/nav.js")), "VERSION='(.*?)'").Groups[1].Value,
    System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Pages.At("TaskBoard/TaskBoard.csproj")), "<Version>(.*?)</Version>").Groups[1].Value);
if (Pages.Different() is { } different) Expect(different == "", true, "The simulator on the guessing page: " + different);
else Console.WriteLine("Without Node.js the simulator on the guessing page is not compared with the mod.");

if (failures > 0)
{
    Console.Error.WriteLine($"{failures} of {checks} checks failed.");
    return 1;
}
Console.WriteLine($"PASS: {checks} checks.");
return 0;
