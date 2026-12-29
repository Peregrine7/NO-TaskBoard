using System;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using UnityEngine;

namespace TaskBoard;

// Turns the camera to your task and keeps it there, as the game's padlock does for a selected target. After each camera
// has moved, and undone before the next, so that no camera, the game's or another mod's, ever starts from where this left it.
internal static class LookAtTask
{
    internal static int? Action;
    private static bool _on, _moved, _due, _warned;
    // How far it has got: 0 is where the camera would be by itself, 1 is on the task.
    private static float _weight;
    private static Vector3 _towards;                // from outside
    private static float _pan, _tilt;               // from the cockpit
    private static CameraBaseState _state;
    private static Transform _parent;
    private static Vector3 _position;
    private static GlobalPosition _place;           // instead, with no parent: the origin may shift in between
    private static Quaternion _rotation;

    internal static void Tick()
    {
        try
        {
            if (Action is not { } action || GameManager.playerInput == null || !GameManager.flightControlsEnabled || InputFieldChecker.InsideInputField) return;
            if (GameManager.playerInput.GetButtonDown(action))
            {
                if (_on) _on = false;
                else if (TaskAim.TryLook(out _)) _on = true;
                else HelpKey.Say("You have no task to look at");
            }
            else if (_on && GameManager.playerInput.GetButtonDown("Center")) _on = false;
        }
        catch (Exception e) { Warn(e); }
    }

    internal static void Undo(CameraStateManager cam)
    {
        _due = true;
        if (!_moved) return;
        _moved = false;
        // A new view has put the camera where it wants it.
        if (cam.currentState != _state || cam.transform.parent != _parent) return;
        cam.transform.localPosition = _parent != null ? _position : _place.ToLocalPosition();
        cam.transform.localRotation = _rotation;
    }

    internal static void Apply(CameraStateManager cam)
    {
        // Once for each camera update.
        if (!_due) return;
        _due = false;
        if (!_on && _weight <= 0f) return;
        CombatHUD hud = SceneSingleton<CombatHUD>.i;
        // Outside only in the chase and orbit views: the others are not about your aircraft.
        bool outside = cam.currentState == cam.chaseState || cam.currentState == cam.orbitState;
        if (cam != SceneSingleton<CameraStateManager>.i || hud == null || hud.aircraft == null || hud.aircraft.disabled || cam.followingUnit != hud.aircraft
            || cam.cameraPivot == null || !(outside || CameraStateManager.cameraMode == CameraMode.cockpit))
        {
            if (hud == null || hud.aircraft == null || hud.aircraft.disabled) _on = false;
            _weight = 0f;
            return;
        }
        if (cam.currentState != _state) _weight = 0f;
        // Nothing left to look at, such as on the ground.
        bool aimed = TaskAim.TryLook(out GlobalPosition place);
        if (!aimed) _on = false;
        if (_on && _weight <= 0f) Begin(cam);
        // The game's own smoothing, for the settings page to apply here too.
        float dt = Time.unscaledDeltaTime, turn = Mathf.Min(2f * dt / Mathf.Max(PlayerSettings.viewSmoothing, 0.01f), 1f);
        _weight = Mathf.MoveTowards(_weight, _on ? 1f : 0f, dt * 2f);
        if (_weight <= 0f) return;

        _state = cam.currentState;
        _parent = cam.transform.parent;
        _position = cam.transform.localPosition;
        _place = cam.transform.position.ToGlobalPosition();
        _rotation = cam.transform.localRotation;
        _moved = true;
        float share = Mathf.SmoothStep(0f, 1f, _weight);
        Vector3 target = place.ToLocalPosition();
        if (outside) Outside(cam, aimed, target, turn, share);
        else Inside(cam, aimed, target, turn, share);
    }

    private static void Begin(CameraStateManager cam)
    {
        _towards = cam.transform.forward;
        Vector3 at = cam.transform.localEulerAngles;
        _pan = Mathf.DeltaAngle(0f, at.y);
        _tilt = Mathf.DeltaAngle(0f, at.x);
    }

    private static void Inside(CameraStateManager cam, bool aimed, Vector3 target, float turn, float share)
    {
        Transform view = cam.transform.parent;
        if (view == null) return;
        if (aimed)
        {
            Vector3 way = view.InverseTransformDirection(target - cam.transform.position);
            (float pan, float tilt) = UnitRules.Look(way.x, way.y, way.z);
            _pan = Mathf.Lerp(_pan, pan, turn);
            _tilt = Mathf.Lerp(_tilt, tilt, turn);
        }
        // A tracked head still moves around whatever it is turned to.
        bool tracked = PlayerSettings.useTrackIR && PlayerSettings.headTrackerType != HeadTrackerType.None;
        if (tracked)
        {
            cam.transform.localRotation = Quaternion.Euler(_tilt * share, _pan * share, 0f) * _rotation;
            return;
        }
        // Turned by angles, not the shortest way, which would go over the top for something behind.
        Vector3 from = _rotation.eulerAngles;
        cam.transform.localRotation = Quaternion.Euler(Mathf.Lerp(Mathf.DeltaAngle(0f, from.x), _tilt, share),
            Mathf.Lerp(Mathf.DeltaAngle(0f, from.y), _pan, share), 0f);
        // Leaning to look past the seat, as the game does.
        if (cam.currentState != cam.cockpitState) return;
        Vector3 at = _position;
        at.x = Mathf.Lerp(at.x, Mathf.Lerp(0f, 0.2f, Mathf.Abs(_pan * 0.015f) - 0.5f) * Mathf.Sign(_pan), share);
        cam.transform.localPosition = at;
    }

    // Round to the far side of the aircraft, as far from it as before and a little above, so that it is not in the way.
    private static void Outside(CameraStateManager cam, bool aimed, Vector3 target, float turn, float share)
    {
        Vector3 pivot = cam.cameraPivot.position, offset = cam.transform.position - pivot;
        Quaternion before = cam.transform.rotation;
        Vector3 way = target - pivot;
        if (aimed && way.sqrMagnitude > 1f) _towards = Vector3.Slerp(_towards, way.normalized, turn).normalized;
        Quaternion facing = Quaternion.LookRotation(_towards, Vector3.up);
        Vector3 wanted = facing * new Vector3(0f, 0.29f, -0.957f) * offset.magnitude;
        Vector3 place = pivot + Vector3.Slerp(offset, wanted, share);
        if (Physics.Linecast(pivot, place, out RaycastHit hit, PhysicsLayers.StaticsMask)) place = hit.point + (pivot - place).normalized;
        cam.transform.SetPositionAndRotation(place, Quaternion.Slerp(before, facing, share));
    }

    internal static void Warn(Exception e)
    {
        if (!_warned) Plugin.Logger.LogWarning("Look at task: " + e);
        _warned = true;
        _on = false;
        _weight = 0f;
    }
}

[HarmonyPatch(typeof(CameraStateManager), "LateUpdate")]
internal static class LookAtTaskCamera
{
    [HarmonyPrefix, HarmonyPriority(Priority.First + 100)]
    private static void Prefix(CameraStateManager __instance)
    {
        try { LookAtTask.Undo(__instance); }
        catch (Exception e) { LookAtTask.Warn(e); }
    }

    // In case the game no longer checks the origin there.
    [HarmonyPostfix, HarmonyPriority(Priority.First)]
    private static void Postfix(CameraStateManager __instance) => LookAtTaskTurn.Apply(__instance);
}

// The camera has just got to where it goes this frame. UI Plus's Steady HUD places the HUD's markers at this very point, so
// turning any later would leave them behind; ArcadeCam finishes its own view here first.
[HarmonyPatch(typeof(CameraStateManager), nameof(CameraStateManager.CheckOriginShift))]
internal static class LookAtTaskTurn
{
    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyBefore("UIPlus", "steadyhudmarkers")]
    private static void Prefix(CameraStateManager __instance) => Apply(__instance);

    internal static void Apply(CameraStateManager cam)
    {
        try { LookAtTask.Apply(cam); }
        catch (Exception e) { LookAtTask.Warn(e); }
    }
}
