using System;

namespace TaskBoard;

internal enum FlightTask { None, Strike, Sead, AntiShip, Intercept, Cap, Recon, Transport, Rtb, Escort, DroneStrike, DroneCap, MissileDefence, Awacs, Csar }
internal enum FlightPhase { Ground, EnRoute, Active, Rtb }
internal enum TargetKind { None, Air, Ship, Radar, Surface }

// What a client can see of one aircraft. Nothing here needs the server to run the mod.
internal struct FlightFacts
{
    public bool OnGround, Human;
    public TargetKind Target;
    public bool Asked;              // that target is the very one a teammate asked to have intercepted
    public float TargetDistance, WeaponRange;
    public bool CargoLoaded;
    public FlightTask Drones;       // what the drones aboard are for, or none
    public bool RadarFitted;        // brought a surveillance radar
    public bool RadarOn;            // and has it switched on
    public bool Lasing;             // has an anti-missile laser, and a missile it is on or has selected
    public bool Armed;              // carries any weapon, spent or not
    public bool AnyAmmo;            // any weapon left, guns included
    public bool OrdnanceSpent;      // carried more than guns, and all of that is gone
    // What it took off with, by weight, each weapon under what it does best.
    public float AirRole, SurfaceRole, RadarRole;
    public bool SurfaceSpent, AirSpent;     // took off with that kind of ordnance, and it is all gone
    public float AirRange, SurfaceRange, RadarRange;    // longest reach of what is still loaded
    public bool Landing;            // known to be landing, or gear down at a friendly base
    public bool HeadingHome;        // no target for a while and steadily pointed at the nearest usable base
    public TargetKind LastTarget;   // the last thing on the ground or at sea it went for, once nothing is selected
    public float LastTargetDistance;
    public bool HasObjective;       // an AI without a target flies to the nearest mission objective
    public float ObjectiveDistance;
    public bool Rescue;             // a player going for a downed pilot, by what they selected or where they are landing
    public float RescueDistance;
}

internal readonly struct FlightIntent
{
    public readonly FlightTask Task;
    public readonly FlightPhase Phase;
    public readonly bool Likely;    // judged from the loadout, not from something the aircraft is doing

    public FlightIntent(FlightTask task, FlightPhase phase, bool likely = false)
    {
        Task = task;
        Phase = phase;
        Likely = likely;
    }
}

// What an aircraft has aboard, as far as it decides which tasks its player can set.
internal struct Load
{
    public bool Cargo, StrikeDrones, CapDrones, Radar, Laser, Jammer;
    public bool Rescue;             // room for a downed pilot, or a hook to lift one
    public bool AirWeapon, SurfaceWeapon, RadarWeapon;      // missiles, bombs and rockets, by what each is mainly for
    public bool AirGun, SurfaceGun;

    // A door gun is no use against aircraft.
    private const float AirGunRating = 0.2f;

    internal void AddWeapon(bool gun, float air, float surface, float radar, float missile)
    {
        if (gun)
        {
            AirGun |= air >= AirGunRating;
            SurfaceGun |= surface > 0f;
        }
        else if (FlightRules.IsDefence(false, air, surface, radar, missile)) Laser = true;
        else
        {
            AirWeapon |= air > Math.Max(surface, radar);
            SurfaceWeapon |= surface > 0f && surface >= air;
            RadarWeapon |= radar > 0f;
        }
    }

    // Guns only decide it for an aircraft that has nothing else to fight with.
    internal readonly bool Suits(FlightTask task)
    {
        bool gunsOnly = !AirWeapon && !SurfaceWeapon && !RadarWeapon;
        return task switch
        {
            FlightTask.Strike => SurfaceWeapon || gunsOnly && SurfaceGun,
            FlightTask.AntiShip => SurfaceWeapon,
            FlightTask.Sead => SurfaceWeapon || RadarWeapon || Jammer,
            FlightTask.Intercept or FlightTask.Cap => AirWeapon || gunsOnly && AirGun,
            FlightTask.DroneStrike => StrikeDrones,
            FlightTask.DroneCap => CapDrones,
            FlightTask.Awacs => Radar,
            FlightTask.MissileDefence => Laser,
            FlightTask.Transport => Cargo,
            FlightTask.Csar => Rescue,
            FlightTask.Recon => true,
            _ => false
        };
    }
}

// A spot on the map in words: its grid reference and, near an airbase, that airbase and the side of it.
internal readonly struct Where
{
    // Within this of an airbase's centre a spot is named after it.
    internal const float Near = 10000f;
    private static readonly string[] Sides = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

    internal readonly string Grid, Name, Side;      // no name when not near one, no side when at it

    internal Where(string grid, string name = null, string side = null)
    {
        Grid = grid ?? "";
        Name = name;
        Side = side;
    }

    internal static Where From(string grid, string name, float east, float north, FlightTask task)
    {
        double distance = Math.Sqrt(east * east + north * north);
        if (distance > Near) return new Where(grid);
        if (distance <= AtRadius(task)) return new Where(grid, name);
        int side = (int)Math.Round(Math.Atan2(east, north) / (Math.PI / 4d));
        return new Where(grid, name, Sides[(side + 8) % 8]);
    }

    // What goes to a spot is at the airbase itself from further off than what flies around one.
    private static float AtRadius(FlightTask task) =>
        task is FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip or FlightTask.DroneStrike or FlightTask.Transport or FlightTask.Csar ? 2000f : 500f;
}

internal static class FlightRules
{
    internal const float ObjectiveRadius = 10000f;
    // This close to what it was attacking, an aircraft with weapons left is still at it, whichever way it points.
    internal const float NearTarget = 10000f;

    // The game's AI drops its drones this far from where they are wanted.
    internal const float DroneRange = 20000f;

    // What a player can set, in the order of the menu, and what Task Boards accept from each other.
    internal static readonly FlightTask[] Settable =
    {
        FlightTask.Strike, FlightTask.Sead, FlightTask.AntiShip, FlightTask.DroneStrike,
        FlightTask.Intercept, FlightTask.Cap, FlightTask.DroneCap,
        FlightTask.Awacs, FlightTask.MissileDefence, FlightTask.Recon, FlightTask.Transport,
        FlightTask.Csar
    };

    // The game picks a pilot up from this close.
    internal const float PickupRange = 500f;
    // Gear down this close to a pilot is for them. A task set within the larger distance is about them.
    internal const float LandingByPilot = 2000f, PilotArea = 5000f;
    // Slow and low, since some helicopters never raise their gear.
    internal static bool IsLandingSpeed(float speed, float height) => speed < 60f && height < 300f;

    // Flown with a radar or a laser, so running out of weapons does not end it.
    internal static bool IsSupport(FlightTask task) => task is FlightTask.Awacs or FlightTask.MissileDefence;

    internal static bool NeedsWeapons(FlightTask task) => !IsSupport(task) && task != FlightTask.Csar;

    internal static bool IsDrones(FlightTask task) => task is FlightTask.DroneStrike or FlightTask.DroneCap;

    // What somebody joining this task flies: they bring no drones, laser or radar of their own.
    internal static FlightTask ForWingman(FlightTask task) => task switch
    {
        FlightTask.DroneStrike => FlightTask.Strike,
        FlightTask.DroneCap or FlightTask.MissileDefence or FlightTask.Awacs => FlightTask.Cap,
        _ => task
    };

    // The game tells the two kinds of drone load apart by name only. With both aboard it is a strike.
    internal static FlightTask DroneTask(string weaponName, FlightTask others) =>
        others != FlightTask.DroneStrike && weaponName != null && weaponName.Contains("A2A") ? FlightTask.DroneCap : FlightTask.DroneStrike;

    internal static bool Winchester(in FlightFacts f) =>
        f.Armed && !f.CargoLoaded && !IsSupport(LikelyTask(f)) && (!f.AnyAmmo || (f.OrdnanceSpent && f.Target == TargetKind.None));

    internal static FlightIntent Resolve(in FlightFacts f)
    {
        if (f.Rescue)
            return new FlightIntent(FlightTask.Csar, f.RescueDistance <= PickupRange ? FlightPhase.Active
                : f.OnGround ? FlightPhase.Ground : FlightPhase.EnRoute);
        if (f.OnGround) return new FlightIntent(LikelyTask(f), FlightPhase.Ground, true);
        if (f.Lasing) return new FlightIntent(FlightTask.MissileDefence, FlightPhase.Active);
        if (f.Landing || Winchester(f)) return new FlightIntent(FlightTask.Rtb, FlightPhase.Rtb);
        if (f.Drones != FlightTask.None)
        {
            // The AI takes them to the nearest objective, whatever it has selected; a player to their target.
            bool there = f.Human ? f.Target != TargetKind.None && f.TargetDistance <= DroneRange
                : f.HasObjective && f.ObjectiveDistance <= DroneRange;
            return new FlightIntent(f.Drones, there ? FlightPhase.Active : FlightPhase.EnRoute);
        }
        // The game's AI always delivers its cargo first; a player may do either.
        if (f.CargoLoaded && (!f.Human || f.Target == TargetKind.None))
            return new FlightIntent(FlightTask.Transport, FlightPhase.EnRoute);
        // The radar keeps working whatever it shoots at on the way. Its circuits point at the base for minutes at a time,
        // so that only means going home once the radar is off.
        if (LikelyTask(f) == FlightTask.Awacs)
            return f.HeadingHome && !f.RadarOn ? new FlightIntent(FlightTask.Rtb, FlightPhase.Rtb)
                : new FlightIntent(FlightTask.Awacs, FlightPhase.EnRoute, true);
        bool committed = Committed(f);
        // The main weapons are gone. A fight on the way home with what is left is still on the way home.
        if (f.Human && !committed && Spent(LikelyTask(f), f)) return new FlightIntent(FlightTask.Rtb, FlightPhase.Rtb, true);
        if (committed)
            return new FlightIntent(TaskAgainst(f.Target),
                f.TargetDistance <= f.WeaponRange ? FlightPhase.Active : FlightPhase.EnRoute);
        if (f.HasObjective && !f.Human)
            return new FlightIntent(LikelyTask(f),
                f.ObjectiveDistance <= ObjectiveRadius ? FlightPhase.Active : FlightPhase.EnRoute, true);
        bool attacking = StillAttacking(f);
        if (attacking && f.LastTargetDistance <= NearTarget)
            return new FlightIntent(TaskAgainst(f.LastTarget), FlightPhase.Active, true);
        if (f.HeadingHome) return new FlightIntent(FlightTask.Rtb, FlightPhase.Rtb);
        return new FlightIntent(attacking ? TaskAgainst(f.LastTarget) : LikelyTask(f), FlightPhase.EnRoute, true);
    }

    // Set to AWACS, by its own pilot: missile defence all the same, for as long as its laser has a missile.
    internal static FlightIntent WhileSet(in FlightIntent set, in FlightFacts f) =>
        set.Task == FlightTask.Awacs && f.Lasing && !f.OnGround ? Resolve(f) : set;

    // Its last target is destroyed or no longer selected, and it has something left for the next one there.
    internal static bool StillAttacking(in FlightFacts f) => f.LastTarget != TargetKind.None && !f.SurfaceSpent;

    // The game's AI only selects what it is going for. A player's target counts when it suits the loadout
    // they came with; anything else picked up on the way is secondary and does not change their task.
    internal static bool Committed(in FlightFacts f)
    {
        if (f.Target == TargetKind.None) return false;
        if (!f.Human) return true;
        if (f.WeaponRange <= 0f) return false;
        if (f.Asked) return true;
        return LikelyTask(f) switch
        {
            FlightTask.Cap => f.Target == TargetKind.Air && !f.AirSpent,
            FlightTask.Strike or FlightTask.Sead => f.Target != TargetKind.Air && !f.SurfaceSpent,
            _ => f.TargetDistance <= f.WeaponRange     // no main weapons to go by, such as a transport
        };
    }

    // Whatever is selected has nothing to do with the task: an aircraft on the way to a target on the ground, or the other way round.
    internal static bool IsAside(FlightTask task, TargetKind target) => task switch
    {
        FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip or FlightTask.DroneStrike => target == TargetKind.Air,
        FlightTask.Intercept or FlightTask.Cap or FlightTask.DroneCap or FlightTask.MissileDefence => target is not (TargetKind.None or TargetKind.Air),
        _ => false
    };

    // Out of the weapons this task needs, whatever else is still aboard.
    internal static bool Spent(FlightTask task, in FlightFacts f) => task switch
    {
        FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip => f.SurfaceSpent,
        FlightTask.Intercept or FlightTask.Cap or FlightTask.Escort => f.AirSpent,
        _ => false
    };

    internal static FlightTask TaskAgainst(TargetKind target) => target switch
    {
        TargetKind.Air => FlightTask.Intercept,
        TargetKind.Ship => FlightTask.AntiShip,
        TargetKind.Radar => FlightTask.Sead,
        TargetKind.Surface => FlightTask.Strike,
        _ => FlightTask.None
    };

    // A strike at a place is on ships once one is selected, and until something on the ground is.
    internal static bool IsOnShips(TargetKind target, bool before) =>
        target == TargetKind.Ship || before && target is TargetKind.None or TargetKind.Air;

    internal static FlightTask LikelyTask(in FlightFacts f)
    {
        if (f.Lasing) return FlightTask.MissileDefence;
        if (f.Drones != FlightTask.None) return f.Drones;
        if (f.CargoLoaded) return FlightTask.Transport;
        // Only the C-75 and the Medusa can fit one. Whatever weapons they bring beside it are secondary.
        if (f.RadarFitted) return FlightTask.Awacs;
        if (f.AirRole <= 0f && f.SurfaceRole <= 0f && f.RadarRole <= 0f) return FlightTask.None;
        if (IsFighter(f.AirRole, f.SurfaceRole, f.RadarRole)) return FlightTask.Cap;
        return f.RadarRole > f.SurfaceRole ? FlightTask.Sead : FlightTask.Strike;
    }

    // Nobody carries bombs or ground missiles to fly CAP, while an attacker often has air-to-air missiles
    // for self-defence. So it takes this many times more air-to-air, by weight, to be a fighter anyway:
    // only a token ground load beside a full set of missiles.
    internal const float GroundBias = 10f;

    internal static bool IsFighter(float air, float surface, float radar) =>
        air > 0f && air >= GroundBias * Math.Max(surface, radar);

    // A weapon counts for what it does best. Most ground missiles can also hit aircraft, but are not
    // brought for that.
    internal static (float Air, float Surface, float Radar) MainRole(float air, float surface, float radar) =>
        air > Math.Max(surface, radar) ? (air, 0f, 0f) : radar > surface ? (0f, 0f, radar) : (0f, surface, 0f);

    // For shooting down missiles, such as the C-75's laser. It is no weapon to fight with.
    internal static bool IsDefence(bool gun, float air, float surface, float radar, float missile) =>
        !gun && missile > Math.Max(air, Math.Max(surface, radar));

    // How badly an airbase wants engineers: the game's own formula, 0 when nothing is broken.
    internal static float RepairNeed(float status, float distance) =>
        (1f - status) * (1f - Math.Min(1f, Math.Max(0.01f, distance / 100000f)));

    // How well a player's flight fits a destination, lower is better; none unless flying roughly at it.
    // It is the distance, stretched by how far off the nose the place is: helicopters weave along valleys,
    // so a near place somewhat to the side is likelier than a far one dead ahead. A place the mission
    // wants this very cargo at comes before any other.
    internal static float? HeadingScore(float distance, float degreesOff, float speed, bool wanted = false)
    {
        if (speed < 15f || degreesOff > (wanted ? 60f : 30f)) return null;
        float turn = degreesOff / 45f;
        return distance / 1000f * (1f + turn * turn) - (wanted ? 10000f : 0f);
    }

    // Where a bearing is on a compass that shows `span` degrees around `heading`, as the game's shows this many: from
    // -0.5 at its left end to 0.5 at its right. `beyond` is -1 or 1 when it is past that end, by the shorter way round.
    internal const float CompassSpan = 90f;
    internal static float OnCompass(float bearing, float heading, float span, out int beyond)
    {
        float off = (float)Math.IEEERemainder(bearing - heading, 360d) / span;
        beyond = off < -0.5f ? -1 : off > 0.5f ? 1 : 0;
        return Math.Max(-0.5f, Math.Min(0.5f, off));
    }

    // Guessed areas are squares this size.
    internal const float AreaSize = 10000f;
    internal static int Square(float metres) => (int)Math.Floor(metres / AreaSize);
    internal static float SquareCentre(int square) => (square + 0.5f) * AreaSize;
    internal const float CapOffset = 2500f;

    // Enemies on the ground within a square this size are one group.
    internal const float GroupSize = 4000f;
    internal static int GroupSquare(float metres) => (int)Math.Floor(metres / GroupSize);

    // How likely an attacker is after a group, lower is better: the nearest, unless it has clearly turned away.
    internal static float GroupScore(float distance, float degreesOff, bool current)
    {
        float turn = degreesOff / 90f;
        return (distance / 1000f + 2f) * (1f + turn * turn) * (current ? 0.7f : 1f);
    }

    // How well an area suits, lower is better, and always an answer: near, ahead and with plenty in it.
    internal static float AreaScore(float distance, float degreesOff, float weight, bool current)
    {
        float turn = degreesOff / 45f;
        return (distance / 1000f + 5f) * (1f + turn * turn) / (1f + 0.1f * Math.Min(weight, 10f)) * (current ? 0.6f : 1f);
    }

    // Of the top speed in the game's encyclopedia, which is in km/h. The figure in the flight parameters
    // is a placeholder for most aircraft.
    internal static float CruiseSpeed(float topSpeedKmh) => topSpeedKmh / 3.6f * 0.75f;

    // Straight-line minutes to go at cruise speed, so it is right from take-off on.
    internal static int? Eta(float distance, float cruise) =>
        cruise < 1f ? null : Math.Max(1, (int)Math.Ceiling(distance / cruise / 60f));

    // Scroll position (1 top, 0 bottom) that puts a row in the middle of a list, as far as the list goes.
    internal static float ScrollTo(float rowMiddle, float view, float content) =>
        content <= view ? 1f : 1f - Math.Min(1f, Math.Max(0f, (rowMiddle - view / 2f) / (content - view)));

    // The zoom at which two places this far apart, as large as they are on the screen now, both fit with room around them. Never
    // closer than it is. None if they do not fit even as far out as the map goes.
    internal static float? ZoomToFit(float zoom, float apart, float view) =>
        apart <= view * 0.75f ? zoom : apart > view * zoom ? null : Math.Max(1f, zoom * view * 0.75f / apart);

    internal const float MinimumAttackRadius = 5000f, TargetArea = 15000f;

    internal static bool IsAttack(FlightTask task) =>
        task is FlightTask.Strike or FlightTask.Sead or FlightTask.AntiShip or FlightTask.Intercept;

    // Attacks are on station within reach of the longest-ranged weapon left that suits them.
    internal static float StationRadius(FlightTask task, in FlightFacts f) => task switch
    {
        FlightTask.Strike or FlightTask.AntiShip => Math.Max(MinimumAttackRadius, f.SurfaceRange),
        FlightTask.Sead => Math.Max(MinimumAttackRadius, Math.Max(f.RadarRange, f.SurfaceRange)),
        FlightTask.Intercept => Math.Max(MinimumAttackRadius, f.AirRange),
        FlightTask.Cap => 20000f,
        FlightTask.DroneStrike or FlightTask.DroneCap => DroneRange,
        FlightTask.Awacs => 30000f,
        FlightTask.Transport or FlightTask.Csar => 3000f,
        FlightTask.Escort => 10000f,
        _ => 15000f
    };

    internal static string Name(FlightTask task) => task switch
    {
        FlightTask.Strike => "STRIKE",
        FlightTask.Sead => "SEAD",
        FlightTask.AntiShip => "ANTI-SHIP",
        FlightTask.Intercept => "INTERCEPT",
        FlightTask.Cap => "CAP",
        FlightTask.Recon => "RECON",
        FlightTask.Transport => "TRANSPORT",
        FlightTask.Rtb => "RTB",
        FlightTask.Escort => "ESCORT",
        FlightTask.DroneStrike => "DRONE STRIKE",
        FlightTask.DroneCap => "DRONE CAP",
        FlightTask.MissileDefence => "MSL DEF",
        FlightTask.Awacs => "AWACS",
        FlightTask.Csar => "CSAR",
        _ => "NO TASK"
    };

    // An airbase's name whole, as the mission gives it, less only the marks that would format text or chat.
    internal static string PlaceName(string airbase) =>
        (airbase ?? "").Replace("<", "").Replace(">", "").Replace("[", "").Replace("]", "").Trim();

    // Beside the task in the list: "Fd42", "Maris Fd42", "NW of Maris Fd42".
    internal static string Destination(in Where where)
    {
        if (where.Grid.Length == 0) return "off the map";
        if (where.Name == null) return where.Grid;
        if (where.Side == null) return $"{where.Name} {where.Grid}";
        string[] words = where.Side.Split('-');
        string side = char.ToUpperInvariant(words[0][0]) + (words.Length > 1 ? char.ToUpperInvariant(words[1][0]).ToString() : "");
        return $"{side} of {where.Name} {where.Grid}";
    }

    // One letter less of a name too long for its line: "Somebody with a long na..".
    internal static string Shorten(string name)
    {
        name = name.TrimEnd('.');
        return name.Length < 2 ? name : name.Substring(0, name.Length - 1).TrimEnd() + "..";
    }

    // `text` on one line or, if it is too long, two. Whatever does not fit on the second is cut off.
    // `fits` says whether a piece fits on line 0, which it may share, or line 1.
    internal static string Wrap(string text, Func<string, int, bool> fits)
    {
        if (fits(text, 0)) return text;
        int split = text.LastIndexOf(' ');
        while (split > 0 && !fits(text.Substring(0, split), 0)) split = text.LastIndexOf(' ', split - 1);
        string first = split > 0 ? text.Substring(0, split) : "", second = text.Substring(split > 0 ? split + 1 : 0);
        while (second.Length > 3 && !fits(second, 1)) second = Shorten(second);
        return first + "\n" + second;
    }

    // A task somebody has just set, for teammates without the mod.
    internal static string Announcement(FlightTask task, in Where where)
    {
        if (where.Name == null) return Announcement(task, where.Grid);
        const string mark = "@";
        string line = Announcement(task, mark);
        if (line == null) return null;
        string place = $"{where.Name} {where.Grid}";
        line = line.Substring(0, line.Length - mark.Length);
        if (where.Side != null) return $"{line.Substring(0, line.TrimEnd().LastIndexOf(' '))} {where.Side} of {place}";
        string on = task is FlightTask.Strike or FlightTask.DroneStrike ? "on " : "at ";
        return (line.EndsWith(" near ") ? line.Substring(0, line.Length - 5) + on : line) + place;
    }

    internal static string Announcement(FlightTask task, string grid) => task switch
    {
        FlightTask.Strike => "Flying a strike near " + grid,
        FlightTask.Sead => "Going after air defences near " + grid,
        FlightTask.AntiShip => "Attacking ships near " + grid,
        FlightTask.Intercept => "Intercepting enemy aircraft near " + grid,
        FlightTask.Cap => "Flying CAP around " + grid,
        FlightTask.DroneStrike => "Flying a drone strike near " + grid,
        FlightTask.DroneCap => "Flying drone CAP around " + grid,
        FlightTask.Awacs => "Flying AWACS around " + grid,
        FlightTask.MissileDefence => "Flying missile defence around " + grid,
        FlightTask.Recon => "Scouting around " + grid,
        FlightTask.Transport => "Flying a transport to " + grid,
        FlightTask.Csar => "Rescuing a downed pilot near " + grid,
        _ => null
    };

    // "KR-67 Ifrit" is an Ifrit. A name without a type number is left whole.
    internal static string Nickname(string airframe)
    {
        airframe = airframe?.Trim() ?? "";
        int space = airframe.IndexOf(' ');
        return space > 0 && airframe.IndexOfAny("0123456789".ToCharArray(), 0, space) >= 0 ? airframe.Substring(space + 1).Trim() : airframe;
    }

    // "Ifrit joining CAP with ...". Just "Joining CAP with ..." before you have an aircraft.
    internal static string WithAirframe(string airframe, string line)
    {
        string name = Nickname(airframe);
        return name.Length == 0 ? line : name + " " + char.ToLowerInvariant(line[0]) + line.Substring(1);
    }

    // The same for joining somebody, by what you will be flying. Their task may not be known yet.
    internal static string Joining(FlightTask task, string player) => task switch
    {
        FlightTask.Strike => "Joining a strike with ",
        FlightTask.Sead => "Joining SEAD with ",
        FlightTask.AntiShip => "Joining a ship strike with ",
        FlightTask.Intercept => "Joining an intercept with ",
        FlightTask.Cap => "Joining CAP with ",
        FlightTask.Recon => "Joining recon with ",
        FlightTask.Transport => "Joining a transport run with ",
        FlightTask.Csar => "Joining a pilot rescue with ",
        _ => "Joining "
    } + player;

    internal static string Name(FlightPhase phase) => phase switch
    {
        FlightPhase.Ground => "ON GROUND",
        FlightPhase.Active => "ACTIVE",
        FlightPhase.Rtb => "RTB",
        _ => "EN ROUTE"
    };
}

// One moment of a task somebody set.
internal struct StationFacts
{
    public bool Working;        // its surveillance radar is on, so it has not left, wherever it is
    public float Distance;          // from the point that was clicked, or the last target there if that is nearer
    public float Radius;            // on station within this: FlightRules.StationRadius
    public bool Attack;             // ends with its targets rather than by leaving an area
    public bool Engaged;            // attack: a live target of this task is selected
    public bool Over;               // targets were selected, and none is left; or the leader is going home
    public bool Following;          // an escort: the station moves, and falling behind is not leaving it
    public bool Homeward;           // no target for a while and steadily pointed at the nearest usable base
    public bool Winchester, OnGround, AtBase;
}

// A set task: en route, on station, then RTB once out of weapons, heading home, or gone from the station.
// Landing at a base after that finishes it.
internal sealed class StationTracker
{
    internal const float LeaveSeconds = 15f, LandedSeconds = 2f;
    private bool _reached, _returning;
    private float _outsideSince = -1f, _landedSince = -1f;

    internal bool Flown { get; private set; }

    // Sent somewhere else: on the way again.
    internal void Redirect()
    {
        _reached = _returning = false;
        _outsideSince = -1f;
    }

    internal bool Finished { get; private set; }

    internal FlightPhase Update(in StationFacts f, float time)
    {
        if (f.OnGround)
        {
            _outsideSince = -1f;
            if (!Flown || !f.AtBase) _landedSince = -1f;
            else if (_landedSince < 0f) _landedSince = time;
            else if (time - _landedSince >= LandedSeconds) Finished = true;
            return FlightPhase.Ground;
        }
        _landedSince = -1f;
        bool near = f.Attack && f.Distance <= FlightRules.NearTarget;
        if (f.Winchester) _returning = true;
        else if (f.Distance <= f.Radius)
        {
            _reached = true;
            _outsideSince = -1f;
            // Weapon range can cover most of the way home, so only being close by, or a new target, resumes an attack.
            if (!f.Attack || f.Engaged || near) _returning = false;
        }
        else if (f.Following) _reached = _returning = false;
        else if (_reached)
        {
            float leave = f.Radius * (f.Engaged ? 2f : 1.5f);
            if (near || f.Working) _returning = false;
            if (near || f.Working || f.Distance <= leave) _outsideSince = -1f;
            else if (_outsideSince < 0f) _outsideSince = time;
            else if (time - _outsideSince >= LeaveSeconds) _returning = true;
        }
        // Long-range weapons reach the target from most of the way home. Before getting there, pointing home
        // means nothing unless the mission is over. Destroying one target is not leaving: there may be a next one.
        if (f.Homeward && f.Distance > FlightRules.NearTarget && (_reached ? f.Attack : f.Over)) _returning = true;
        Flown |= _returning || _reached || f.Over;
        return _returning ? FlightPhase.Rtb : _reached ? FlightPhase.Active : FlightPhase.EnRoute;
    }
}
