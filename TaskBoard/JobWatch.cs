using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace TaskBoard;

// Whether a recon or a transport task at a place has been done, by anybody on your side. From the first look on: what was
// there or known before does not count. Attacks and rescues go by what becomes of their targets instead.
internal sealed class JobWatch
{
    private const float ReconArea = 5000f, ViewRange = 10000f, ViewSeconds = 15f, Stale = 30f;
    private const float DropArea = 3000f, BaseArea = 5000f;

    // Seen lately, or delivered before.
    private readonly HashSet<PersistentID> _known = new(), _aloft = new();
    private readonly List<Airbase> _bases = new();
    private bool _started;
    private float _viewSince = -1f;

    // `by` is whose deliveries count, if not anybody's.
    internal bool Done(FlightTask task, Delivery delivery, GlobalPosition at, FactionHQ hq, Predicate<Player> by = null)
    {
        if (task is not (FlightTask.Recon or FlightTask.Transport)) return false;
        bool done = task == FlightTask.Recon ? Found(at, hq) | Viewed(at, hq) : Delivered(delivery, at, hq, by) | Captured(delivery, at, hq);
        // Whatever the first look finds was there already.
        if (_started) return done;
        _started = true;
        return false;
    }

    // An enemy on the ground or at sea that your side did not know of, or had lost sight of.
    private bool Found(GlobalPosition at, FactionHQ hq)
    {
        bool found = false;
        foreach (var tracked in hq.trackingDatabase)
        {
            TrackingInfo info = tracked.Value;
            if (Time.timeSinceLevelLoad - info.lastSpottedTime > Stale) _known.Remove(tracked.Key);
            else if (info.TryGetUnit(out Unit unit)
                && UnitTarget.SortOf(unit, hq) is UnitSort.Radar or UnitSort.Vehicle or UnitSort.Building or UnitSort.Ship
                && _known.Add(tracked.Key) && TaskRequests.Flat(info.GetPosition() - at) <= ReconArea) found = true;
        }
        return found;
    }

    // Long enough to see that nothing is there.
    private bool Viewed(GlobalPosition at, FactionHQ hq)
    {
        // Off the ground a little, so that a bump is not in the way.
        GlobalPosition spot = TaskAim.Surface(at);
        spot.y += 5f;
        Vector3 aim = spot.ToLocalPosition();
        bool seen = false;
        foreach (PersistentID id in hq.factionUnits)
            if (UnitRegistry.TryGetUnit(id, out Unit unit) && unit is Aircraft aircraft && !aircraft.disabled && aircraft.radarAlt > 1f
                && FastMath.InRange(aircraft.transform.position, aim, ViewRange)
                // A building on the very spot does not hide it.
                && (!Physics.Linecast(aircraft.transform.position, aim, out RaycastHit hit, PhysicsLayers.StaticsMask) || FastMath.InRange(hit.point, aim, 50f)))
            {
                seen = true;
                break;
            }
        if (!seen) _viewSince = -1f;
        else if (_viewSince < 0f) _viewSince = Time.timeSinceLevelLoad;
        return seen && Time.timeSinceLevelLoad - _viewSince >= ViewSeconds;
    }

    // Put down there since: off the hook and out of its parachute.
    private bool Delivered(Delivery delivery, GlobalPosition at, FactionHQ hq, Predicate<Player> by)
    {
        // Troops are there to take the base.
        if (delivery == Delivery.Capture) return false;
        bool delivered = false;
        HashSet<Unit> slung = null;
        foreach (PersistentID id in hq.factionUnits)
        {
            if (!UnitRegistry.TryGetUnit(id, out Unit unit) || unit is not (GroundVehicle or Container) || unit.disabled || !Suits(unit.definition, delivery)) continue;
            slung ??= Slung(hq);
            if (slung.Contains(unit) || unit.GetComponentInChildren<CargoDeploymentSystem>() != null)
            {
                _known.Remove(id);
                _aloft.Add(id);
            }
            // Vehicles that a depot builds have no owner, and nobody has flown them in.
            else if ((_aloft.Contains(id) || unit is GroundVehicle { Networkowner: var owner } && owner != null || unit is Container container && container.NetworkownerID != PersistentID.None)
                && !IsFalling(unit) && _known.Add(id) && TaskRequests.Flat(unit.GlobalPosition() - at) <= DropArea
                && (by == null || Bringer(unit) is { } player && player != null && by(player))) delivered = true;
        }
        return delivered;
    }

    // None if the AI did.
    private static Player Bringer(Unit unit) => unit is GroundVehicle vehicle ? vehicle.Networkowner
        : unit is Container container && UnitRegistry.TryGetUnit(container.NetworkownerID, out Unit from) && from is Aircraft aircraft ? aircraft.Player : null;

    // Some go out of the back without a parachute. Containers for ships float.
    private static bool IsFalling(Unit unit) =>
        unit.GlobalPosition().y > 5f && !Physics.Raycast(unit.transform.position + Vector3.up, Vector3.down, unit.definition.height + 2f, PhysicsLayers.RadarAltSources);

    private static bool Suits(UnitDefinition unit, Delivery delivery) =>
        delivery != Delivery.None ? TransportGuess.IsFor(unit, delivery) : Array.Exists(Deliveries.All, any => TransportGuess.IsFor(unit, any));

    private static HashSet<Unit> Slung(FactionHQ hq)
    {
        var slung = new HashSet<Unit>();
        foreach (PersistentID id in hq.factionUnits)
            if (UnitRegistry.TryGetUnit(id, out Unit unit) && unit is Aircraft aircraft && !aircraft.disabled)
                foreach (WeaponStation station in aircraft.weaponStations)
                    foreach (Weapon weapon in station.Weapons)
                        if (weapon is SlingloadHook hook && hook != null && hook.GetSuspendedUnit() is { } load && load != null) slung.Add(load);
        return slung;
    }

    // Does not say which airbase it is, as your side may not have found it.
    private bool Captured(Delivery delivery, GlobalPosition at, FactionHQ hq)
    {
        if (delivery is not (Delivery.Capture or Delivery.None)) return false;
        if (!_started)
            foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
                if (airbase != null && airbase.center != null && !airbase.AttachedAirbase && airbase.CurrentHQ != hq
                    && TaskRequests.Flat(airbase.center.GlobalPosition() - at) <= BaseArea) _bases.Add(airbase);
        return _bases.Exists(airbase => airbase != null && airbase.CurrentHQ == hq);
    }
}
