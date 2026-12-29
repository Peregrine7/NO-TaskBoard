using UnityEngine;

namespace TaskBoard;

// Where the task you have set, or joined, is right now: for the HUD's marker, and for looking at it, which goes by more
// than that. Unlike your line on the map this stays with the task while you select something else on the way. Once you are
// heading home it is the airbase.
internal static class TaskAim
{
    private static GlobalPosition _asked, _ground;
    private static bool _known;

    internal static bool TryGet(out GlobalPosition position, out Unit unit)
    {
        position = default;
        unit = null;
        SetTask own = FlightBoard.OwnTask;
        FlightEntry mine = FlightBoard.Entries.Find(e => e.Mine);
        if (own == null || mine == null || mine.Aircraft == null || mine.Aircraft.disabled) return false;
        if (mine.Intent.Phase == FlightPhase.Rtb)
        {
            if (!mine.Position.HasValue || mine.Area || mine.Guessed) return false;
            position = OnGround(mine.Position.Value);
            return true;
        }
        if (own.Leader is null)
        {
            if (own.Target is { Gone: false } target) unit = target.Unit;
            position = own.Position;
        }
        else if (own.Escort)
        {
            unit = mine.Leader?.Aircraft;
            if (unit == null || unit.disabled) return false;
            position = unit.GlobalPosition();
            return true;
        }
        else
        {
            // Not towards a mere guess.
            if (!mine.Position.HasValue || mine.Area || mine.Guessed) return false;
            unit = mine.Target;
            position = mine.Position.Value;
        }
        Settle(ref position, ref unit, mine.Intent.Task, mine.Aircraft);
        return true;
    }

    // For looking there is nearly always something: with a leader who has no target it is the leader, and without a task of
    // your own what yours is worked out to be, home or a guess included.
    internal static bool TryLook(out GlobalPosition position)
    {
        if (TryGet(out position, out _)) return true;
        FlightEntry mine = FlightBoard.Entries.Find(e => e.Mine);
        if (mine == null || mine.Aircraft == null || mine.Aircraft.disabled) return false;
        bool home = mine.Intent.Phase == FlightPhase.Rtb;
        if (mine.Leader?.Aircraft is { } leader && leader != null && !leader.disabled && !(home && mine.Position.HasValue))
        {
            position = leader.GlobalPosition();
            return true;
        }
        if (!mine.Position.HasValue || mine.Intent.Task == FlightTask.None) return false;
        position = mine.Position.Value;
        Unit unit = mine.Target;
        if (home) position = OnGround(position);
        else Settle(ref position, ref unit, mine.Intent.Task, mine.Aircraft);
        return true;
    }

    // Where whoever you escort is going. Looking at your task is looking at them.
    internal static bool TryGetEscorted(FlightEntry mine, out GlobalPosition position, out Unit unit, out FlightTask task)
    {
        position = default;
        unit = null;
        task = FlightTask.None;
        if (mine.Escorted is not { } leader) return false;
        position = leader.Position.Value;
        unit = leader.Target;
        task = leader.Intent.Task;
        Settle(ref position, ref unit, task, mine.Aircraft);
        return true;
    }

    private static void Settle(ref GlobalPosition position, ref Unit unit, FlightTask task, Aircraft own)
    {
        FactionHQ hq = own.NetworkHQ;
        // The list is only read now and then, while the unit moves on.
        if (unit != null && !unit.disabled && hq != null && hq.TryGetKnownPosition(unit, out GlobalPosition known)) position = known;
        else
        {
            unit = null;
            position = OnGround(position);
            // A place in the air has no height of its own: level with you, unless the ground there is higher.
            if (UnitRules.InAir(task)) position.y = Mathf.Max(position.y, own.GlobalPosition().y);
        }
    }

    // Open to a ship: the sea bed is below the water.
    internal static bool IsWater(GlobalPosition position) =>
        !Physics.Raycast(new GlobalPosition(position.x, 10000f, position.z).ToLocalPosition(), Vector3.down, out RaycastHit hit, 11000f, PhysicsLayers.StaticsMask)
        || hit.point.ToGlobalPosition().y < 0f;

    // A click on the map has no height. An airbase on a ship does, and is not part of the ground.
    private static GlobalPosition OnGround(GlobalPosition position)
    {
        if (_known && _asked == position) return _ground;
        _asked = position;
        _known = true;
        return _ground = Surface(position);
    }

    internal static GlobalPosition Surface(GlobalPosition position)
    {
        position.y = Physics.Raycast(new GlobalPosition(position.x, 10000f, position.z).ToLocalPosition(), Vector3.down, out RaycastHit hit, 11000f, PhysicsLayers.StaticsMask)
            ? Mathf.Max(Mathf.Max(0f, position.y), hit.point.ToGlobalPosition().y) : Mathf.Max(0f, position.y);
        return position;
    }
}
