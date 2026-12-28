using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;
using UnityEngine;

namespace TaskBoard;

// Where a loaded transport is probably going, by the rules the game's own AI delivers by. They are
// repeated here because the lists the AI reads are only filled in on the server. A player may go
// anywhere, so for them a place counts only while they are pointed at it. No guess is a fine answer.
internal static class TransportGuess
{
    private enum Cargo { None, Repair, LandSupply, NavalSupply, Troops, Vehicle, Drones }

    // Need: how much the AI would want to go there. The nearest is taken where need is equal.
    private readonly struct Place
    {
        internal readonly GlobalPosition Position;
        internal readonly string Name;
        internal readonly float Need;
        internal readonly bool Wanted;      // a mission objective for this very cargo

        internal Place(GlobalPosition position, string name, float need, bool wanted = false)
        {
            Position = position;
            Name = name;
            Need = need;
            Wanted = wanted;
        }
    }

    private static readonly List<Place> Places = new();
    private static readonly List<Cargo> Aboard = new();

    internal static bool TryGuess(Aircraft aircraft, FactionHQ hq, bool human, out GlobalPosition position, out string name)
    {
        position = default;
        name = null;
        ReadCargo(aircraft);
        if (Aboard.Count == 0) return false;
        Cargo cargo = Aboard[0];
        GlobalPosition here = aircraft.GlobalPosition();
        Places.Clear();
        // The AI's planes airdrop everything but drones at an airbase; its helicopters go by what is aboard.
        if (!human && cargo != Cargo.Drones && aircraft.GetControlsFilter() is not HeloControlsFilter)
        {
            AddRepair(hq, here);
            if (Places.Count == 0) AddFrontAirbase(hq, here);
        }
        // The AI delivers its first slot first. A player may be going anywhere any slot is good for.
        else if (!human) Add(cargo, hq, here, false);
        else
        {
            foreach (Cargo carried in Aboard) Add(carried, hq, here, true);
            if (Aboard.Exists(carried => carried != Cargo.Drones)) AddDeadAirbases(hq);
        }

        float best = float.MaxValue;
        foreach (Place place in Places)
        {
            Vector3 to = place.Position - here;
            to.y = 0f;
            float distance = to.magnitude;
            float? score = human
                ? FlightRules.HeadingScore(distance, Vector3.Angle(Flat(aircraft.transform.forward), to), aircraft.speed, place.Wanted)
                : distance / 1000000f - place.Need;
            if (!score.HasValue || score.Value >= best) continue;
            best = score.Value;
            position = place.Position;
            name = place.Name;
        }
        return name != null;
    }

    // Troops aboard, and at or on the way to a base that your side knows it can take.
    internal static bool IsCapture(Aircraft aircraft, FactionHQ hq, GlobalPosition at, out GlobalPosition position, out string name)
    {
        position = default;
        name = null;
        if (!Suits(aircraft, Delivery.Capture)) return false;
        Places.Clear();
        AddCapture(hq, true);
        AddCaptureObjectives(hq);
        int found = Places.FindIndex(place => FastMath.InRange(place.Position, at, 1000f));
        if (found < 0) return false;
        position = Places[found].Position;
        name = Places[found].Name;
        return true;
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    private static void ReadCargo(Aircraft aircraft)
    {
        Aboard.Clear();
        foreach (WeaponStation station in aircraft.weaponStations)
        {
            Cargo cargo = Kind(station);
            if (cargo != Cargo.None && !Aboard.Contains(cargo)) Aboard.Add(cargo);
        }
    }

    // Whether something in the hold, or on the hook, is for this. An empty hook is for nothing yet.
    internal static bool Suits(Aircraft aircraft, Delivery delivery)
    {
        foreach (WeaponStation station in aircraft.weaponStations)
        {
            if (station.WeaponInfo == null || station.Ammo <= 0) continue;
            if (station.WeaponInfo.troops && delivery == Delivery.Capture) return true;
            foreach (Weapon weapon in station.Weapons)
                if (weapon is UnitCargo hold && hold != null && Left(hold).Exists(unit => IsFor(unit, delivery))
                    || weapon is SlingloadHook hook && hook != null && hook.GetSuspendedUnit() is { } slung && slung != null && IsFor(slung.definition, delivery)) return true;
        }
        return false;
    }

    private static readonly System.Reflection.FieldInfo Carried = AccessTools.Field(typeof(UnitCargo), "carriedUnits");

    // The list the game gives out keeps what has been dropped already.
    private static List<UnitDefinition> Left(UnitCargo hold) =>
        Carried?.GetValue(hold) is List<CarriedUnit> left ? left.FindAll(unit => unit != null).ConvertAll(unit => unit.GetDefinition())
        : hold.GetCargoDefinitions() ?? new List<UnitDefinition>();

    internal static bool IsFor(UnitDefinition unit, Delivery delivery)
    {
        if (unit == null || unit.unitPrefab == null) return false;
        return delivery switch
        {
            Delivery.Repair => unit.unitPrefab.TryGetComponent(out Repairer _),
            Delivery.Resupply or Delivery.NavalResupply => unit.unitPrefab.TryGetComponent(out Rearmer rearmer) && rearmer.Naval == (delivery == Delivery.NavalResupply),
            Delivery.Capture => Deliveries.BringsTroops(unit.captureStrength),
            Delivery.AirDefence => UnitRules.IsAirDefence(Mathf.Max(unit.roleIdentity.antiAir, unit.roleIdentity.antiMissile), unit.roleIdentity.antiSurface),
            _ => false
        };
    }

    private static Cargo Kind(WeaponStation station)
    {
        WeaponInfo info = station.WeaponInfo;
        if (info == null || station.Ammo <= 0) return Cargo.None;
        if (info.troops) return Cargo.Troops;
        if (info.mountedUnit) return Cargo.Drones;
        if (!info.cargo) return Cargo.None;
        foreach (Weapon weapon in station.Weapons)
        {
            if (weapon is not UnitCargo carried || carried == null || carried.shownDefinition == null) continue;
            GameObject prefab = carried.shownDefinition.unitPrefab;
            if (prefab == null) continue;
            if (prefab.TryGetComponent(out Repairer _)) return Cargo.Repair;
            if (prefab.TryGetComponent(out Rearmer rearmer)) return rearmer.Naval ? Cargo.NavalSupply : Cargo.LandSupply;
            if (carried.shownDefinition is VehicleDefinition) return Cargo.Vehicle;
        }
        return Cargo.None;
    }

    private static void Add(Cargo cargo, FactionHQ hq, GlobalPosition here, bool human)
    {
        switch (cargo)
        {
            case Cargo.Repair:
                AddRepair(hq, here);
                break;
            case Cargo.LandSupply:
            case Cargo.NavalSupply:
                AddRearm(hq, cargo == Cargo.NavalSupply);
                break;
            case Cargo.Troops:
                AddCapture(hq, human);
                if (human) AddCaptureObjectives(hq);
                else AddObjective(hq, here);
                break;
            case Cargo.Vehicle:
                if (hq.TryGetNearestGroundEnemy(here, out TrackingInfo enemy))
                    Places.Add(new Place(enemy.lastKnownPosition, PlaceNames.InList(enemy.lastKnownPosition, FlightTask.Transport), 0f));
                AddObjective(hq, here);
                break;
            case Cargo.Drones:
                AddObjective(hq, here);
                break;
        }
    }

    // Your own airbases without a working hangar, grey on the map. Players bring them all sorts of cargo.
    private static void AddDeadAirbases(FactionHQ hq)
    {
        foreach (Airbase airbase in hq.GetAirbases())
            if (airbase != null && airbase.center != null && !airbase.AttachedAirbase && !airbase.AnyHangarsAvailable())
                Places.Add(At(airbase, 0f));
    }

    // Engineers go where most is broken.
    private static void AddRepair(FactionHQ hq, GlobalPosition here)
    {
        foreach (Airbase airbase in hq.GetAirbases())
        {
            if (airbase == null || airbase.AttachedAirbase) continue;
            float need = FlightRules.RepairNeed(airbase.GetStatus(), FastMath.Distance(here, airbase.center.GlobalPosition()));
            if (need > 0f) Places.Add(At(airbase, need));
        }
    }

    // With nothing to repair, planes reinforce the airbase nearest the fighting.
    private static void AddFrontAirbase(FactionHQ hq, GlobalPosition here)
    {
        GlobalPosition front;
        if (hq.TryGetNearestGroundEnemy(here, out TrackingInfo enemy)) front = enemy.lastKnownPosition;
        else if (TryNearestObjective(hq, here, out GlobalPosition objective)) front = objective;
        else return;
        Airbase airbase = hq.GetNearestAirbase(front.ToLocalPosition());
        if (airbase != null && !airbase.AttachedAirbase) Places.Add(At(airbase, 0f));
    }

    private static void AddRearm(FactionHQ hq, bool naval)
    {
        if (hq.RearmMissionController == null) return;
        foreach (Unit unit in hq.RearmMissionController.UnitsNeedingRearm)
            if (unit != null && !unit.disabled && unit.definition != null && (naval ? unit is Ship : unit is GroundVehicle))
            {
                float missing = unit.GetAmmoValue().Missing;
                if (missing > 0f) Places.Add(new Place(unit.GlobalPosition(), unit.definition.unitName, missing));
            }
    }

    private static void AddCapture(FactionHQ hq, bool human)
    {
        // The AI only takes enemy bases, once half destroyed, but how damaged one is would give away something
        // your side may not have seen. Players also take ones that nobody holds.
        foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
            if (AreaGuess.IsFound(airbase) && Takeable(airbase, hq) && (human || airbase.CurrentHQ != null))
                Places.Add(At(airbase, 0f));
    }

    private static bool Takeable(Airbase airbase, FactionHQ hq) =>
        airbase != null && !airbase.AttachedAirbase && airbase.CurrentHQ != hq && airbase.center != null
        && airbase.SavedAirbase != null && airbase.SavedAirbase.Capturable;

    // The airbases the mission is asking your side to capture right now, and only those it shows you.
    private static void AddCaptureObjectives(FactionHQ hq)
    {
        if (!MissionPosition.TryGetActiveObjectives(hq, out List<Objective> objectives) || objectives == null) return;
        foreach (Objective objective in objectives)
        {
            if (objective is not CaptureAirbaseObjective capture || objective.SavedObjective.Hidden) continue;
            foreach (ObjectivePosition target in ((IObjectiveWithPosition)capture).Positions)
                foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
                    if (Takeable(airbase, hq) && FastMath.InRange(airbase.center.GlobalPosition(), target.Position, 1000f))
                        Places.Add(At(airbase, 0f, true));
        }
    }

    private static void AddObjective(FactionHQ hq, GlobalPosition here)
    {
        if (TryNearestObjective(hq, here, out GlobalPosition objective))
            Places.Add(new Place(objective, PlaceNames.InList(objective, FlightTask.Transport), 0f));
    }

    // The game's own TryGetClosestObjectivePosition also finds objectives that the mission hides.
    internal static bool TryNearestObjective(FactionHQ hq, GlobalPosition here, out GlobalPosition nearest)
    {
        nearest = default;
        if (!MissionPosition.TryGetActiveObjectives(hq, out List<Objective> objectives) || objectives == null) return false;
        float best = float.MaxValue;
        foreach (Objective objective in objectives)
        {
            if (objective is not IObjectiveWithPosition placed || objective.SavedObjective.Hidden || Markers.IsServerPing(objective)) continue;
            foreach (ObjectivePosition target in placed.Positions)
            {
                float distance = FastMath.Distance(here, target.Position);
                if (distance >= best) continue;
                best = distance;
                nearest = target.Position;
            }
        }
        return best < float.MaxValue;
    }

    private static Place At(Airbase airbase, float need, bool wanted = false) =>
        new(airbase.center.GlobalPosition(), FlightRules.PlaceName(airbase.SavedAirbase.DisplayName), need, wanted);
}
