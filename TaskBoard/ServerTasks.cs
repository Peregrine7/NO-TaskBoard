using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace TaskBoard;

// Tasks a server suggests to your side, on servers that do (docs/SERVER.md). They are requests like any other, except that no player made
// them: who has joined one goes from game to game as it does for the rest.
internal static class ServerTasks
{
    private const float AskEvery = 5f, Follow = 3000f;
    private static readonly Dictionary<int, TaskRequest> Known = new();
    private static readonly List<ServerTask> Read = new();
    private static readonly List<int> Over = new();
    private static int _revision, _asked;       // _asked: an answer to what was asked before a new mission or side is dropped
    private static float _next;
    private static bool _waiting;

    internal static IEnumerable<TaskRequest> All => Known.Values;

    internal static void Tick(FactionHQ hq)
    {
        if (!ServerLink.HasTasks)
        {
            if (Known.Count > 0) Reset();
            return;
        }
        foreach (TaskRequest request in Known.Values)
        {
            // An aircraft moves on: its task goes where your side sees it, and so does yours if you have joined.
            if (request.ToldUnit == 0 || !UnitRegistry.TryGetUnit(new PersistentID { Id = request.ToldUnit }, out Unit unit) || unit == null
                || !hq.TryGetKnownPosition(unit, out GlobalPosition known)) continue;
            request.Position = known;
            FlightBoard.MoveOwn((request.Owner, request.Number), known, Follow);
        }
        if (_waiting || Time.unscaledTime < _next) return;
        Ask().Forget();
    }

    private static async UniTaskVoid Ask()
    {
        int asked = _asked;
        _waiting = true;
        string answer = await ServerLink.Ask(ServerTask.List(_revision));
        if (asked != _asked) return;
        _waiting = false;
        _next = Time.unscaledTime + AskEvery;
        if (!ServerTask.TryParse(answer, Read, out int revision)) return;
        _revision = revision;
        Over.Clear();
        foreach (int number in Known.Keys)
            if (!Read.Exists(t => t.Number == number)) Over.Add(number);
        foreach (int number in Over)
        {
            // Done, or nothing left to find there, so those on it are free again. All of them, so nobody takes over the lead.
            SetTask own = FlightBoard.OwnTask;
            Known.Remove(number);
            if (own == null || own.Request != (ServerTask.Owner, number)) continue;
            FlightBoard.TakeOver(null);
            TaskRequests.GoOn(own);
        }
        foreach (ServerTask task in Read)
        {
            if (!Known.TryGetValue(task.Number, out TaskRequest request))
                Known[task.Number] = request = new TaskRequest { Server = true, Number = task.Number, Since = Time.unscaledTime };
            request.Task = task.Task;
            request.ToldUnit = task.Unit;
            request.Text = task.Text;
            request.Delivery = request.ToldDelivery = task.Task != FlightTask.Transport ? Delivery.None
                : Deliveries.In(task.Text, UnitRegistry.TryGetUnit(new PersistentID { Id = task.Unit }, out Unit unit) && unit is Ship);
            request.Position = new GlobalPosition(task.X, 0f, task.Z);
        }
        FlightBoard.Hurry();
    }

    internal static void Reset()
    {
        Known.Clear();
        _asked++;
        _revision = 0;
        _waiting = false;
        _next = 0f;
    }
}
