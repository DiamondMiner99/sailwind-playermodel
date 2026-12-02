using System;
using System.Reflection;
using UnityEngine;

namespace SailwindPlayerModel
{
    /// <summary>
    /// The rope the local player holds with the Hand Over Hand mod, read from its public HandOverHandApi.TryGetHold by
    /// reflection, so neither mod needs the other. Without Hand Over Hand, or with one older than the API, nothing is held.
    /// </summary>
    internal static class HandOverHandBridge
    {
        private delegate bool HoldReader(out GPButtonRopeWinch winch, out Vector3 belay, out Vector3 hand, out float through, out bool running);
        private delegate bool CrewShower(GPButtonRopeWinch winch, object holder, Vector3 hand, Vector3 toward, Vector3 away, Vector3 feet);
        private delegate bool CoilReader(out GPButtonRopeWinch winch, out Vector3 belay, out Vector3 hand, out float coiled);
        private delegate float CrewCoilShower(GPButtonRopeWinch winch, object holder, Vector3 holding, Vector3 right, Vector3 feet);
        private static CoilReader _readCoil;
        private static CrewCoilShower _showCrewCoil;

        /// <summary>
        /// The rope the local player coils with Hand Over Hand: its winch, where the rope leaves it, where the coil is held
        /// (in front of the eyes), and the meters in the coil so far. False when not coiling, or without it.
        /// </summary>
        public static bool TryGetCoil(out GPButtonRopeWinch winch, out Vector3 belay, out Vector3 hand, out float coiled)
        {
            winch = null;
            belay = hand = Vector3.zero;
            coiled = 0f;
            Find();
            if (_readCoil == null) return false;
            try
            {
                return _readCoil(out winch, out belay, out hand, out coiled) && winch != null;
            }
            catch (Exception e)
            {
                _readCoil = null;
                Plugin.Log?.LogWarning("[Interaction] Hand Over Hand's coiling could not be read: " + e.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>
        /// Has Hand Over Hand draw a crewmate's rope coming up into the coil in their hand this frame (holding, the hand the
        /// coil hangs from; right, their right; feet, where they stand; holder, the same object every frame). Returns the
        /// meters in their coil as Hand Over Hand draws it, which stops growing once all the rope is in; below 0 when it
        /// does not draw it.
        /// </summary>
        public static float ShowCrewCoil(GPButtonRopeWinch winch, object holder, Vector3 holding, Vector3 right, Vector3 feet)
        {
            Find();
            if (_showCrewCoil == null || winch == null) return -1f;
            try { return _showCrewCoil(winch, holder, holding, right, feet); }
            catch (Exception e)
            {
                _showCrewCoil = null;
                Plugin.Log?.LogWarning("[Interaction] Hand Over Hand could not draw a crewmate's coiling: " + e.GetBaseException().Message);
                return -1f;
            }
        }

        private const string HandOverHandGuid = "com.diamondminer99.handoverhand";

        private static bool _looked;
        private static HoldReader _read;
        private static Func<RopeController, float> _ropeMeters;
        private static CrewShower _showCrew;

        /// <summary>
        /// Has Hand Over Hand draw a crewmate's rope held in these hands this frame (hand, where their hold is; toward and
        /// away, the hand nearer the winch first; feet, where they stand; holder, the same object every frame). False when
        /// it does not: an older Hand Over Hand, or its rope tails not drawn here.
        /// </summary>
        public static bool ShowCrewHold(GPButtonRopeWinch winch, object holder, Vector3 hand, Vector3 toward, Vector3 away, Vector3 feet)
        {
            Find();
            if (_showCrew == null || winch == null) return false;
            try { return _showCrew(winch, holder, hand, toward, away, feet); }
            catch (Exception e)
            {
                _showCrew = null;
                Plugin.Log?.LogWarning("[Interaction] Hand Over Hand could not draw a crewmate's rope: " + e.GetBaseException().Message);
                return false;
            }
        }

        /// <summary>Hand Over Hand's meters of hand rope from one end of the rope's range to the other, or 0 without it.</summary>
        public static float RopeMeters(RopeController rope)
        {
            Find();
            if (_ropeMeters == null || rope == null) return 0f;
            try { return _ropeMeters(rope); }
            catch (Exception e)
            {
                _ropeMeters = null;
                Plugin.Log?.LogWarning("[Interaction] Hand Over Hand's rope travel could not be read: " + e.GetBaseException().Message);
                return 0f;
            }
        }

        public static bool TryGetHold(out GPButtonRopeWinch winch, out Vector3 belay, out Vector3 hand, out float through, out bool running)
        {
            winch = null;
            belay = hand = Vector3.zero;
            through = 0f;
            running = false;
            Find();
            if (_read == null) return false;
            try
            {
                return _read(out winch, out belay, out hand, out through, out running) && winch != null;
            }
            catch (Exception e)
            {
                _read = null;
                Plugin.Log?.LogWarning("[Interaction] Hand Over Hand's hold could not be read: " + e.GetBaseException().Message);
                return false;
            }
        }

        private static void Find()
        {
            if (_looked) return;
            _looked = true;
            try
            {
                // By Hand Over Hand's plugin entry, not a search of every loaded type, which logs a warning when it is absent.
                BepInEx.PluginInfo info;
                if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(HandOverHandGuid, out info) || info == null || info.Instance == null) return;
                Type api = info.Instance.GetType().Assembly.GetType("SailwindHandOverHand.HandOverHandApi", false);
                if (api == null) return;
                MethodInfo method = api.GetMethod("TryGetHold", BindingFlags.Public | BindingFlags.Static);
                if (method != null) _read = (HoldReader)Delegate.CreateDelegate(typeof(HoldReader), method, false);
                MethodInfo meters = api.GetMethod("RopeMeters", BindingFlags.Public | BindingFlags.Static);
                if (meters != null) _ropeMeters = (Func<RopeController, float>)Delegate.CreateDelegate(typeof(Func<RopeController, float>), meters, false);
                MethodInfo crew = api.GetMethod("ShowCrewHold", BindingFlags.Public | BindingFlags.Static);
                if (crew != null && crew.ReturnType == typeof(bool))
                    _showCrew = (CrewShower)Delegate.CreateDelegate(typeof(CrewShower), crew, false);
                MethodInfo coil = api.GetMethod("TryGetCoil", BindingFlags.Public | BindingFlags.Static);
                if (coil != null && coil.ReturnType == typeof(bool))
                    _readCoil = (CoilReader)Delegate.CreateDelegate(typeof(CoilReader), coil, false);
                MethodInfo crewCoil = api.GetMethod("ShowCrewCoil", BindingFlags.Public | BindingFlags.Static);
                if (crewCoil != null && crewCoil.ReturnType == typeof(float))
                    _showCrewCoil = (CrewCoilShower)Delegate.CreateDelegate(typeof(CrewCoilShower), crewCoil, false);
                if (_read != null) Plugin.Log?.LogInfo("[Interaction] Hand Over Hand found: hands go on a rope held with it.");
            }
            catch (Exception e)
            {
                _read = null;
                _ropeMeters = null;
                _showCrew = null;
                _readCoil = null;
                _showCrewCoil = null;
                Plugin.Log?.LogWarning("[Interaction] Hand Over Hand's hold could not be read: " + e.GetBaseException().Message);
            }
        }
    }

    /// <summary>
    /// Both hands coiling a winch's rope by hand (<see cref="InteractionKind.Coil"/>, the Hand Over Hand mod): one hand
    /// holds the coil in front of the chest, the one on the winch's side goes out along the rope toward the winch and
    /// brings each loop back to it, a loop for every LoopMeters of rope coiled, so the hands stop when the coiling stops.
    /// For the local player the meters coiled come from Hand Over Hand; for a crewmate they come at its own pace while
    /// they coil (RemoteMetersPerSecond).
    /// </summary>
    internal sealed class CoilGrip
    {
        public Vector3 PalmHold, PalmGather, Along;
        public bool RightHolds;
        // Hand Over Hand's coiling pace (meters a second), for a crewmate.
        public const float RemoteMetersPerSecond = 1.2f;
        // A loop of Hand Over Hand's coil takes about this much rope (meters).
        private const float LoopMeters = 1.3f;
        // How far out along the rope the gathering hand goes for a loop (meters).
        private const float OutMost = 0.45f;
        // The holding hand within this share of its arm's reach of the shoulders' middle, and this far in front of them.
        private const float HoldShare = 0.7f;
        private const float ChestClear = 0.22f;
        // How far beside the holding hand the gathering one comes back to (meters).
        private const float Beside = 0.07f;
        private float _last, _phase, _activity;
        private bool _have;

        public void Update(Vector3 belay, Vector3 hand, float coiled, Vector3 bodyRight, Vector3 bodyFwd,
            Vector3 shoulderR, Vector3 shoulderL, float reachR, float reachL, float dt)
        {
            Vector3 mid = (shoulderR + shoulderL) * 0.5f;
            // The hand on the winch's side gathers, the other holds.
            bool rightGathers = Vector3.Dot(belay - mid, bodyRight) >= 0f;
            RightHolds = !rightGathers;
            float holdReach = Mathf.Max(0.2f, (RightHolds ? reachR : reachL) * HoldShare);
            Vector3 hold = mid + Vector3.ClampMagnitude(hand - mid, holdReach);
            float ahead = Vector3.Dot(hold - mid, bodyFwd);
            if (ahead < ChestClear) hold += bodyFwd * (ChestClear - ahead);

            float delta = _have ? coiled - _last : 0f;
            _last = coiled;
            _have = true;
            if (float.IsNaN(delta) || float.IsInfinity(delta) || delta < 0f) delta = 0f;
            bool moving = delta > 1e-5f;
            _activity = Mathf.MoveTowards(_activity, moving ? 1f : 0f, Mathf.Max(dt, 0f) * (moving ? 6f : 2f));
            _phase = Mathf.Repeat(_phase + delta / LoopMeters, 1f);

            Vector3 along = belay - hold;
            Along = along.sqrMagnitude > 1e-6f ? along.normalized : bodyFwd;
            Vector3 side = bodyRight * (rightGathers ? Beside : -Beside);
            // Out along the rope and back, a loop at a time.
            Vector3 gather = hold + side + Along * (Mathf.Sin(Mathf.PI * _phase) * OutMost * _activity);
            Vector3 shoulder = rightGathers ? shoulderR : shoulderL;
            float reach = Mathf.Max(0.2f, (rightGathers ? reachR : reachL) * 0.92f);
            Vector3 fromShoulder = gather - shoulder;
            if (fromShoulder.magnitude > reach) gather = shoulder + fromShoulder.normalized * reach;
            PalmHold = hold - side * 0.5f;
            PalmGather = gather;
        }

        public void Release()
        {
            _have = false;
            _activity = 0f;
        }
    }

    /// <summary>
    /// Both hands on a rope hauled by hand from a winch (<see cref="InteractionKind.Haul"/>). The rope runs from where it
    /// leaves the deck (the belay) to where it ends in the hand. The hands sit on that line, a stroke apart, ahead of the
    /// hand point toward the belay. As rope comes in, one hand pulls back along the rope to the hand point while the other
    /// reaches forward above it and takes the next grip, hand over hand. The stroke follows the rope that comes in, not a
    /// clock, so the hands stop when the rope stops. When the rope runs out under right click, it slides through the
    /// hands and they stay put. Once the rope stops, the hands settle a stroke apart on it.
    ///
    /// For the local player the hand point and the rope through the hands come from Hand Over Hand. For a crewmate the
    /// hand point is in front of the eyes, the way Hand Over Hand places it, and the rope through the hands is worked out
    /// from the rope's length, which co-op keeps in step.
    /// </summary>
    internal sealed class HaulGrip
    {
        // Rope pulled per stroke of one hand, in meters.
        private const float Stroke = 0.3f;
        // How far the reaching hand clears the rope at the middle of its reach, in meters.
        private const float Lift = 0.07f;
        // The most strokes a second; faster rope slides through the hands.
        private const float MaxStrokesPerSecond = 2.5f;
        // For a crewmate, meters of rope per unit of the rope's length when Hand Over Hand is not installed here to say
        // (HandOverHandBridge.RopeMeters). It only sets how fast a crewmate's hands go round.
        private const float RemoteMetersPerLength = 5f;
        // How far in front of the eyes a crewmate's hand is, as Hand Over Hand's default HandReach.
        public const float RemoteHandReach = 0.6f;
        // The hands are kept within ReachShare of either arm's full reach, the nearer one (at the hold point) within
        // HoldShare of that again, so the arms bend as they haul rather than reach out straight and stop short of the
        // rope. A stroke is never shorter than MinStroke, and the far hand stays ChestClear in front of the chest when
        // the rope comes from behind.
        private const float ReachShare = 0.92f;
        private const float HoldShare = 0.8f;
        private const float MinStroke = 0.05f;
        private const float ChestClear = 0.15f;

        private float _phase;
        private float _lastThrough;
        private bool _haveThrough;
        private float _activity;
        private RopeController _rope;
        private float _lastLength;
        // How far a crewmate stood from the winch last frame, and how far they have walked from it (toward it, negative)
        // that rope coming in or going out has not yet been set against: their rope's length arrives in steps, a few
        // frames apart, while they walk every frame. It fades over WalkKept seconds, so a walk long done does not eat a
        // haul made standing. And whether their rope's meters came from Hand Over Hand, so a walk can be set against them.
        private float _lastAway, _walk;
        private bool _metersKnown;
        private const float WalkKept = 0.5f;
        // With the hands this close (rope led from behind), they hold it side by side this far from the middle (meters)
        // and do not go round.
        private const float SideBySide = 0.06f;
        private float _remoteThrough;
        private float _remoteMeters;
        private LineRenderer _line;

        public Vector3 PalmR, PalmL, Axis;
        /// <summary>The hand nearer the belay, where a drawn rope reaches the hands.</summary>
        public Vector3 Front;

        /// <summary>
        /// Rope through the hands for a crewmate, from the change in the rope's length since the last frame, less what
        /// came in or went out as they walked away from the winch or back toward it (<paramref name="bodyAt"/>, where they
        /// stand): Hand Over Hand holds a rope taken by its tail at one place, so that rope went with the body, not
        /// through the hands, as it does for the local player.
        /// </summary>
        public float RemoteThrough(RopeController rope, Vector3 bodyAt, float dt)
        {
            if (rope == null) return _remoteThrough;
            float away = Vector3.Distance(bodyAt, rope.transform.position);
            if (float.IsNaN(away) || float.IsInfinity(away)) away = _lastAway;
            if (!ReferenceEquals(rope, _rope))
            {
                _rope = rope;
                _lastLength = rope.currentLength;
                _lastAway = away;
                _walk = 0f;
                float meters = HandOverHandBridge.RopeMeters(rope);
                _metersKnown = meters > 0f && !float.IsNaN(meters) && !float.IsInfinity(meters);
                _remoteMeters = _metersKnown ? meters : RemoteMetersPerLength;
            }
            float length = rope.currentLength;
            float hauled = (_lastLength - length) * _remoteMeters;
            _walk = _walk * Mathf.Exp(-Mathf.Max(dt, 0f) / WalkKept) + (away - _lastAway);
            _lastLength = length;
            _lastAway = away;
            // In meters only when Hand Over Hand measured the rope here; otherwise the hands just go round with the rope.
            if (_metersKnown)
            {
                float spent = hauled > 0f ? Mathf.Clamp(_walk, 0f, hauled) : hauled < 0f ? Mathf.Clamp(_walk, hauled, 0f) : 0f;
                hauled -= spent;
                _walk -= spent;
            }
            _remoteThrough += hauled;
            return _remoteThrough;
        }

        /// <summary>
        /// Places the hands for this frame: on the rope from the belay, the nearer one at the hold point brought within
        /// reach of the shoulders (<paramref name="shoulderR"/>, <paramref name="shoulderL"/>, each arm reaching
        /// <paramref name="reachR"/>, <paramref name="reachL"/> from its shoulder), the other a stroke toward the belay,
        /// going hand over hand as rope comes through them.
        /// </summary>
        public void Update(Vector3 belay, Vector3 hand, float through, bool running, Vector3 bodyRight, Vector3 bodyFwd,
            Vector3 shoulderR, Vector3 shoulderL, float reachR, float reachL, float dt)
        {
            // Within reach: the hold point brought in toward the shoulders. A point in front of the chest no further than
            // nearest from between the shoulders is within ReachShare of either arm.
            Vector3 mid = (shoulderR + shoulderL) * 0.5f;
            float half = 0.5f * Vector3.Distance(shoulderR, shoulderL);
            float reach = Mathf.Min(reachR, reachL) * ReachShare;
            float nearest = Mathf.Sqrt(Mathf.Max(0.01f, reach * reach - half * half));
            Vector3 back = mid + Vector3.ClampMagnitude(hand - mid, nearest * HoldShare);
            // In front of the chest, not in it (a hand point low and close, looking down at the feet).
            float ahead = Vector3.Dot(back - mid, bodyFwd);
            if (ahead < ChestClear) back += bodyFwd * (ChestClear - ahead);
            Vector3 along = belay - back;
            Axis = along.sqrMagnitude > 1e-6f ? along.normalized : Vector3.down;
            // The far hand a stroke toward the belay, or less where that would be out of reach, or into the chest when the
            // rope comes from behind.
            Vector3 d = back - mid;
            float dA = Vector3.Dot(d, Axis);
            float stroke = -dA + Mathf.Sqrt(Mathf.Max(0f, dA * dA - d.sqrMagnitude + nearest * nearest));
            float fwd = Vector3.Dot(Axis, bodyFwd);
            if (fwd < -0.01f) stroke = Mathf.Min(stroke, Mathf.Max(0f, Vector3.Dot(d, bodyFwd) - ChestClear) / -fwd);
            if (float.IsNaN(stroke) || float.IsInfinity(stroke)) stroke = Stroke;
            // At least MinStroke apart, unless that would put the far hand into the chest; then together.
            stroke = Mathf.Clamp(stroke, fwd < -0.01f ? 0f : MinStroke, Stroke);
            float perStroke = Mathf.Max(stroke, MinStroke);

            float delta = _haveThrough ? through - _lastThrough : 0f;
            _lastThrough = through;
            _haveThrough = true;
            bool together = stroke < MinStroke;
            if (running || together || float.IsNaN(delta) || float.IsInfinity(delta)) delta = 0f;
            float most = MaxStrokesPerSecond * perStroke * Mathf.Max(dt, 0f);
            delta = Mathf.Clamp(delta, -most, most);

            bool moving = Mathf.Abs(delta) > 1e-5f;
            _activity = Mathf.MoveTowards(_activity, moving ? 1f : 0f, dt * (moving ? 8f : 3f));
            _phase = Mathf.Repeat(_phase + delta / perStroke, 2f);
            if (!moving)
            {
                // Settle a stroke apart: the hand that was pulling goes on to the hand point, or back to the front if it
                // had barely started, and the other takes the far end.
                float frac = _phase - Mathf.Floor(_phase);
                float goal = frac < 0.5f ? 0f : 1f;
                frac = Mathf.MoveTowards(frac, goal, dt * 1.5f);
                _phase = Mathf.Floor(_phase) + Mathf.Min(frac, 0.9999f);
            }

            float p = _phase - Mathf.Floor(_phase);
            bool rightPulls = _phase < 1f;
            Vector3 pull = back + Axis * (stroke * (1f - p));
            Vector3 reaching = back + Axis * (stroke * p)
                + LiftDir(rightPulls ? -bodyRight : bodyRight) * (Lift * Mathf.Sin(p * Mathf.PI) * _activity);
            PalmR = rightPulls ? pull : reaching;
            PalmL = rightPulls ? reaching : pull;
            Front = (1f - p) >= p ? pull : reaching;
            if (together)
            {
                PalmR = back + bodyRight * SideBySide;
                PalmL = back - bodyRight * SideBySide;
                Front = back;
            }
        }

        private Vector3 LiftDir(Vector3 side)
        {
            Vector3 lift = Vector3.ProjectOnPlane(Vector3.up + side * 0.6f, Axis);
            return lift.sqrMagnitude > 1e-6f ? lift.normalized : Vector3.up;
        }

        /// <summary>
        /// The rope from the belay to the front hand, drawn for a crewmate (Hand Over Hand draws the local player's own).
        /// It takes the look of the rope it continues.
        /// </summary>
        public void DrawRope(RopeController rope, Vector3 belay, Transform parent)
        {
            LineRenderer source = rope != null ? rope.GetComponent<LineRenderer>() : null;
            if (source == null || parent == null)
            {
                HideRope();
                return;
            }
            if (_line == null)
            {
                var go = new GameObject("HaulRope");
                go.transform.SetParent(parent, false);
                _line = go.AddComponent<LineRenderer>();
                _line.useWorldSpace = true;
                _line.positionCount = 2;
            }
            _line.gameObject.layer = source.gameObject.layer;
            _line.sharedMaterial = source.sharedMaterial;
            _line.textureMode = source.textureMode;
            _line.alignment = source.alignment;
            _line.colorGradient = source.colorGradient;
            _line.shadowCastingMode = source.shadowCastingMode;
            _line.receiveShadows = source.receiveShadows;
            _line.widthMultiplier = source.widthMultiplier;
            _line.startWidth = source.startWidth;
            _line.endWidth = source.endWidth;
            _line.SetPosition(0, belay);
            _line.SetPosition(1, Front);
            if (!_line.enabled) _line.enabled = true;
        }

        public void HideRope()
        {
            if (_line != null && _line.enabled) _line.enabled = false;
        }

        public void Release()
        {
            _haveThrough = false;
            _activity = 0f;
            _rope = null;
            HideRope();
        }

        public void Destroy()
        {
            Release();
            if (_line != null) UnityEngine.Object.Destroy(_line.gameObject);
            _line = null;
        }
    }
}
