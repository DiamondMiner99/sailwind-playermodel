using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace SailwindPlayerModel
{
    /// <summary>Live tuning for sitting. Every value applies immediately from the F1 menu.</summary>
    public static class SeatingTuning
    {
        private const string Section = "7. Seating";

        public static ConfigEntry<bool> Enabled { get; private set; }
        public static ConfigEntry<KeyboardShortcut> SitKey { get; private set; }
        public static ConfigEntry<bool> ShowSeatedLabel { get; private set; }
        public static ConfigEntry<float> SettleSeconds { get; private set; }
        public static ConfigEntry<float> EyeAboveSeat { get; private set; }
        public static ConfigEntry<bool> StovesBurn { get; private set; }
        public static ConfigEntry<bool> ShowBodyWhenSeated { get; private set; }
        public static ConfigEntry<float> BodyFadeBelowShoulders { get; private set; }
        public static ConfigEntry<float> BodyFadeAboveHips { get; private set; }
        public static ConfigEntry<bool> ArmsOnTables { get; private set; }

        public static void Bind(ConfigFile cfg)
        {
            Enabled = cfg.Bind(Section, "Enabled", true,
                "Sit on chairs (right-click a chair that is set down) and on ledges, rails, crates, benches and spars (the sit key). The seat has to be on the boat you are aboard, or ashore when you are ashore. Any movement key or jump stands you up. A ship's wheel, rope winch, anchor winch or bilge pump whose handles are within reach of where you sit is worked from the seat: the movement keys work it instead of standing you up, so click it to let go first. One of those out of reach stands you up to it, and so does one carried out of reach or round behind you while you work it. A Shipyard Expansion tiller and another mod's control, such as HMS Leopard's oars or the Realistic Skies telescope, are worked from the seat with no reach test, so sit within arm's reach of one or your hands will not be on it. A sail pusher always stands you up, and so does a wheel or winch held with the mouse (the game's steer with mouse and winches with mouse settings).");
            SitKey = cfg.Bind(Section, "SitKey", new KeyboardShortcut(KeyCode.X),
                "Sit on whatever you are looking at, if it is at seat height, or on the floor. Pressed again while sitting on a ledge or rail, swings your legs over to the other side; on a spar such as the bowsprit, switches between straddling it and sitting with both legs on one side; on the floor, changes how you sit. Does nothing while you hold a control, including one you work from the seat. It works while you hold other keys, such as the movement keys.");
            ShowSeatedLabel = cfg.Bind(Section, "ShowSeatedLabel", true,
                "Show a dim (seated) label at the bottom of the screen while sitting in first person.");
            SettleSeconds = cfg.Bind(Section, "SettleSeconds", 0.45f,
                new ConfigDescription("How long sitting down takes, in seconds.", new AcceptableValueRange<float>(0.1f, 1.5f)));
            EyeAboveSeat = cfg.Bind(Section, "EyeAboveSeat", 0.78f,
                new ConfigDescription("Height of your view above the seat while sitting, in meters.", new AcceptableValueRange<float>(0.5f, 1.1f)));
            StovesBurn = cfg.Bind(Section, "StovesBurn", true,
                "Sit on a lit stove for too long and your pants start smoking, then catch fire and throw you off it.");
            ShowBodyWhenSeated = cfg.Bind(Section, "ShowBodyWhenSeated", true,
                "While sitting in first person, show your own legs and body without the arms, fading out from the hips up to the chest.");
            BodyFadeBelowShoulders = cfg.Bind(Section, "BodyFadeBelowShoulders", 0.05f,
                new ConfigDescription("Where your seated body is fully see-through, in meters below the shoulders.", new AcceptableValueRange<float>(-0.2f, 0.6f)));
            BodyFadeAboveHips = cfg.Bind(Section, "BodyFadeAboveHips", 0f,
                new ConfigDescription("Where your seated body is fully solid, in meters above the hip joints. Everything lower shows completely.", new AcceptableValueRange<float>(-0.3f, 0.5f)));
            ArmsOnTables = cfg.Bind(Section, "ArmsOnTables", true,
                "Sitting with your feet down at a table, a hand with nothing to hold rests on the tabletop instead of your thigh. Seen in third person; in first person your arms are hidden while you sit.");
        }
    }

    /// <summary>How a seated body sits: where its legs go and, on the floor, what its arms do.</summary>
    public enum SeatPose : byte
    {
        FeetDown = 0,           // feet on the floor in front
        Dangle = 1,             // hanging over a drop
        Straddle = 2,           // a leg down each side of a spar
        FloorLegsOut = 3,       // on the floor: legs out in front, leaning back on both hands
        FloorCrossLegged = 4,   // on the floor: cross-legged, hands on the knees
        FloorKneeUp = 5,        // on the floor: right knee up with the arm over it, left leg out
        FloorKneesHugged = 6,   // on the floor: both knees up, arms round the shins
    }

    /// <summary>
    /// The local player sitting down: on a chair (right-click it, the way the game's beds work) or on anything at
    /// seat height (the sit key). Held items and looking around keep working, and a tiller or another mod's sticky
    /// control (oars, a telescope) can be worked from the seat. Any movement key or jump stands you back up where you
    /// sat down from, once such a control is let go of.
    ///
    /// BUILT ON THE GAME'S OWN BED. Sleep.EnterBed turns off the physics controller and the observer mirror,
    /// then pins the observer (the visual player the camera hangs off) to the bed every frame. The physics
    /// controller stays frozen where the player was standing, in the boat's own frame, so turning both back on
    /// returns the player to that spot however far the boat has sailed. Sitting does the same, except that it
    /// leaves mouse look and the pointer alone, so items can still be used.
    ///
    /// ONE HOLDER OF THE CONTROLS AMONG SEVERAL. Charts, markets, sticky controls, beds, sleep, recovery and other
    /// mods turn the controls off and on around a seat. While sitting, their turn-offs are counted and their
    /// hand-backs are kept by the seat (SeatKeepsControlsPatch), so closing a chart, letting go of a tiller or waking
    /// up never stands the player up. A seat ends only for a reason: the seat is gone, the game took over (a bed,
    /// recovery, the shipyard), the player left that boat, something moved the controller, the chair was picked up
    /// or tipped over, the water, taking a control that is not worked from the seat, one worked from the seat being
    /// carried out of reach or round behind the shoulder, a key, the hot seat, or a view guard. Standing up hands the controls back only when nothing else still holds them; otherwise that holder's
    /// own hand-back does it, and if nothing in sight holds them for a while and nothing hands them back, they are
    /// handed back anyway.
    ///
    /// TWO COPIES OF EVERY BOAT. The ship you see has almost no solid colliders: its items' own colliders
    /// (triggers) and a copy of the hull the game makes for cleaning (HullPlayerCollider, layer 12). The deck,
    /// rails, masts, crosstrees and bowsprit the player actually walks on belong to the boat's walking copy
    /// (layer 8), which sails somewhere else entirely, and the physics controller walks on that copy. The two
    /// share local coordinates (PlayerControllerMirror copies the controller's local position straight onto the
    /// observer), so every seat raycast is also cast through the walking copy, mapped through the boat's local
    /// space, and a seat found there is kept in the visible boat's local space.
    ///
    /// Every seat position is kept in its anchor's frame (the chair, the boat, or the collider sat on), so the
    /// seat rides with a boat, a rolling deck, or a chair sliding across it.
    /// </summary>
    public class Seating : MonoBehaviour
    {
        public static Seating Instance { get; private set; }

        private sealed class Seat
        {
            public Transform Anchor;
            public PickupableItem Item;     // the chair, crate or barrel, when sitting on one
            public Transform Ignore;        // what is sat on, left out of the probes that follow
            public bool OnBoat;             // anchored to the boat itself, through its walking copy
            public Vector3 LocalSurface;    // the seat surface under the hips, anchor-local
            public Vector3 LocalForward;    // which way the player faces, anchor-local
            public Vector3 LocalEdge;       // the edge the legs go over (ledge seats)
            public Vector3 LocalAxis;       // along the spar (spar seats)
            public bool Edge;               // a ledge seat, whose legs can swing to the other side
            public bool Spar;               // a spar seat, switching between straddling and one side
            public bool Floor;              // sitting on the floor itself, cycling through the floor poses
            public float SparWidth;
            public SeatPose Pose;
            public float FloorBelow;        // meters from the seat surface down to the floor the feet rest on
            public Transform AboardBoat;    // GameState.currentBoat when the player sat
        }

        /// <summary>A raycast hit in the visible frame, whichever copy of the boat it was found on.</summary>
        private struct Hit
        {
            public Vector3 Point, Normal;
            public float Distance;
            public Collider Collider;
            public bool Walk;       // on the boat's walking copy, and brought back to the visible boat
        }

        // The table in front of the seat, if any: the middle of its near edge and its up, in the frame of what it is
        // part of, found by ProbeTable. The item it is, when it is one, so picking it up drops it.
        private Transform _tableFrame;
        private Vector3 _tableLocalEdge, _tableLocalUp;
        private PickupableItem _tableItem;
        private float _nextTableProbe;
        private const float TableProbeSeconds = 0.5f;
        private const float TableMinAboveSeat = 0.08f, TableMaxAboveSeat = 0.5f;

        private struct SparShape
        {
            public Vector3 Center;  // the crown, halfway across
            public Vector3 Axis;    // level, along the spar
            public Vector3 Across;  // level, across it
            public float Width;
        }

        private const float HipAboveSurface = 0.10f;   // the hip joint over the surface it sits on
        private const float HipSetback = 0.12f;        // hips in from the edge the legs go over
        private const float LegReach = 0.62f;          // a floor farther below the seat than this: legs dangle
        private const float RiseSeconds = 0.3f;
        // A top counts as level up to about 50 degrees of slope, so a rounded rail's crown and a bevelled ledge
        // can be sat on.
        private const float LevelNormal = 0.65f;
        // Highest seat above the feet: a balcony or quarterdeck rail is about a meter and a bit.
        private const float MaxSeatHeight = 1.25f;
        // A spar is at most this wide across its top, at least this long, and has nothing this far under either
        // side. A gunwale is as narrow, but the deck is right under its inboard side, so it stays a ledge.
        private const float SparMaxWidth = 0.34f;
        private const float SparMinLength = 0.7f;
        private const float SparOpenBelow = 0.9f;
        // A spar looked at within about 50 degrees of its length is straddled; looked at across, sat on sideways.
        private const float StraddleLookDot = 0.64f;

        private Seat _seat;
        private float _sitTime;
        private Vector3 _startEyeLocal;
        private float _startYaw, _targetYaw;
        private bool _settleYaw;
        private bool _rising;
        private float _riseTime;
        private Vector3 _riseFrom;
        private bool _controlTaken;
        private bool _holdingFromSeat;   // working a tiller, a stock control in reach, or another mod's control while seated
        // That hold reads the movement keys, so they do not stand the player up. One held with the mouse does not read them,
        // and the game can miss its release (a camera key or a menu while the button is down), so the keys stay live there.
        private bool _holdUsesKeys;
        // The stock wheel, winch or pump latched as worked from this seat, and how long its handles have been past
        // the outer band. The latch is on the control itself, so a heeling boat or a wheel turning under the hands
        // never re-decides the seat; only letting go, taking another control, or a new sit does.
        private Transform _seatedControl;
        private float _outOfReachFor;
        private bool _reachLost;
        private float _lastNeed;
        private float _lastOffFacing;

        // The seat is one holder of the controls among several: charts, markets, sticky controls, beds and other mods
        // turn them off and on around it. While the seat holds them, SeatKeepsControlsPatch counts the others'
        // turn-offs and skips their hand-backs, and standing up hands them back only when nothing else still has them.
        private int _heldElsewhere;          // SetPlayerControl(false) calls by other code while the seat holds the controls, not yet handed back
        private bool _ownCall;               // Seating's own SetPlayerControl calls, which are not counted
        private int _tickFrame;              // the last frame Update ran; the patch stands aside once Update stops
        private Transform _frozenParent;     // where the switched-off controller was left when sitting
        private Vector3 _frozenLocal;        // aboard: its local position on the walking copy
        private Vector3 _frozenFromAnchor;   // ashore: its offset from the seat's anchor, world space
        private const string TookControl = "took a control";
        private const string ReachLost = "the control moved out of reach";
        private const string FacingLost = "the seat turned away from the control";
        // How far past the reach a latched control may drift, and for how long, before the seat ends. Inside the
        // band the arms simply stretch and fall short, so a wave or a quick heel cannot bounce a player off a seat.
        private const float ReachSlackMeters = 0.30f;
        private const float OutOfReachSeconds = 0.5f;
        // Farthest round from the seat's facing a control may be and still be worked from it: the seated turn plus
        // about 70 degrees of natural sideways reach. Past that the arms would have to go behind the back.
        private const float MaxOffFacingDeg = 100f;
        // A control behind a ledge seat is turned to only if it is about this much past the reach. Measured before the
        // turn, which can move the hips across the ledge; the reach test after the turn has the last word.
        private const float TurnToControlSlackMeters = 0.5f;
        // A seat turned on the spot leaves this much of MaxOffFacingDeg spare, so a little heel does not undo it at once.
        private const float TurnedFacingMarginDeg = 10f;
        // The same slack for the facing as for the distance: a seat that turns under the player (a crate on a heeling
        // deck, a chair sliding round) has to carry the control this far past it before the seat ends.
        private const float FacingSlackDeg = 15f;
        private const float MovedMeters = 0.3f;
        // Stood up without the controls: once nothing that could be holding them is in sight for this long, and nothing
        // has handed them back, they are handed back anyway, so a turn-off that is never paired cannot freeze the player.
        private const float StrandedSeconds = 10f;
        private bool _watchStranded;
        private float _strandedFor;          // unscaled seconds with the controls off and no holder in sight
        private Transform _strandedParent;   // the switched-off controller's parent and local position last frame, to tell
        private Vector3 _strandedLocal;      // when something is still moving it

        // Turning the view with the body when the legs swing over or the seat changes: added on top of the
        // player's own mouse look, eased, so they can keep looking around during it.
        private float _turnGoal, _turnDone, _turnVel;
        // A swing the long way round goes back the way the last one came, so the legs pass over the same side.
        // SyntyBody turns the body by the same rule.
        private float _swingSign = 1f;

        private string _hint;
        private float _hintUntil;
        private GUIStyle _labelStyle;
        private float _labelScale;       // the SailwindSkin.UiScale _labelStyle was built at

        // The hot seat: seconds sat on a lit stove (cooling off twice as fast once off it), when the pants stop
        // burning, and a hop off the stove owed once control is back.
        private const float SmokeAfterSeconds = 3f;
        private const float IgniteAfterSeconds = 6f;     // the pants catch fire while still sitting...
        private const float ThrowAfterSeconds = 9f;      // ...and a few seconds later the player jumps off
        private const float BurnSeconds = 4f;            // still burning this long after getting off
        private float _heat;
        private float _burnUntil;
        private bool _smokeHinted;
        private bool _hopOwed;
        private float _smoke01, _fire01, _steam01;
        // Rain on the stove: the most it slows the heating (heavy rain takes about three times as long to catch)
        // and how much faster it burns out a fire that caught anyway.
        private const float RainHeatingFloor = 0.3f;
        private const float RainBurnsOutFaster = 1.5f;
        private StoveFuelTrigger[] _stoveFuel;
        private PickupableItem _stoveFuelOf;

        private static readonly AccessTools.FieldRef<PlayerCrouching, bool> CrouchingRef =
            AccessTools.FieldRefAccess<PlayerCrouching, bool>("crouching");
        private static readonly AccessTools.FieldRef<StoveFuelTrigger, int> CurrentFuelRef =
            AccessTools.FieldRefAccess<StoveFuelTrigger, int>("currentFuel");
        private static readonly AccessTools.FieldRef<OVRPlayerController, Vector3> MoveThrottleRef =
            AccessTools.FieldRefAccess<OVRPlayerController, Vector3>("MoveThrottle");

        /// <summary>Smoke coming off the local player's pants, 0 to 1.</summary>
        public static float Smoke01 { get { return Instance != null ? Instance._smoke01 : 0f; } }

        /// <summary>Flames on the local player's pants, 0 to 1.</summary>
        public static float Fire01 { get { return Instance != null ? Instance._fire01 : 0f; } }

        /// <summary>Steam off the local player's pants where rain meets the heat, 0 to 1.</summary>
        public static float Steam01 { get { return Instance != null ? Instance._steam01 : 0f; } }

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void OnDisable()
        {
            try { _seat = null; ClearSeatedControl(); if (_controlTaken || _rising) FinishStand(); }
            catch (System.Exception e) { Plugin.Log.LogError("[Seating] " + e); }
        }

        /// <summary>True while the local player is sitting.</summary>
        public static bool IsSeated { get { return Instance != null && Instance._seat != null; } }

        /// <summary>
        /// Where the local player's hips are, which way they face, where the legs go, and the height of the floor
        /// under the feet. False when not sitting.
        /// </summary>
        public static bool TryGetSeat(out Vector3 hips, out Vector3 forward, out SeatPose pose, out float floorY)
        {
            hips = forward = Vector3.zero; pose = SeatPose.FeetDown; floorY = 0f;
            var s = Instance != null ? Instance._seat : null;
            if (s == null || s.Anchor == null) return false;
            Vector3 surface = s.Anchor.TransformPoint(s.LocalSurface);
            hips = surface + Vector3.up * HipAboveSurface;
            forward = Flat(s.Anchor.TransformDirection(s.LocalForward));
            pose = s.Pose;
            floorY = surface.y - s.FloorBelow;
            return true;
        }

        /// <summary>
        /// The table in front of the local player's seat: the middle of its near edge and the way its top faces. False
        /// when not sitting with the feet down, with no table found, or with ArmsOnTables off.
        /// </summary>
        public static bool TryGetTable(out Vector3 edge, out Vector3 up)
        {
            edge = up = Vector3.zero;
            var me = Instance;
            if (me == null || me._seat == null || me._tableFrame == null || me._seat.Pose != SeatPose.FeetDown) return false;
            if (SeatingTuning.ArmsOnTables == null || !SeatingTuning.ArmsOnTables.Value) return false;
            edge = me._tableFrame.TransformPoint(me._tableLocalEdge);
            up = me._tableFrame.TransformDirection(me._tableLocalUp).normalized;
            return true;
        }

        /// <summary>
        /// Where the local player lies in one of the game's beds: the head, the direction the feet point along the
        /// bed, and the direction the chest faces. False when not in a bed.
        ///
        /// The bed's first child ("sleep pos") sits at the pillow end facing the foot of the bed, and the game
        /// pins the view there, so the head is placed from the view itself.
        /// </summary>
        public static bool TryGetLying(out Vector3 head, out Vector3 along, out Vector3 up)
        {
            head = along = up = Vector3.zero;
            Transform bed = GameState.inBed;
            if (bed == null) return false;
            Transform sleepPos = bed.childCount > 0 ? bed.GetChild(0) : bed;
            up = sleepPos.up;
            along = Vector3.ProjectOnPlane(sleepPos.forward, up);
            if (along.sqrMagnitude < 1e-6f) return false;
            along.Normalize();
            Vector3 eyePos = Refs.observerMirror != null ? EyeWorld(Refs.observerMirror.transform) : sleepPos.position;
            // The head bone sits a little below and behind the eyes of a face turned to the sky.
            head = eyePos - up * HeadBelowSleepPos - along * 0.03f;
            // The game's bed view sits low over the mattress, so a body laid at the head's height sank into it
            // with only the face showing. Lift it until the back rests on the bed's own top.
            head += up * BedLift(bed, head, along, up);
            return true;
        }

        // How far the head bone is from resting on the bed's top. The back of a body lying face up is about 0.11 m below
        // its head bone.
        //
        // The top is found by casting down onto the WORLD, not onto the bed's own colliders: vanilla EnterBed switches the
        // bed object's collider off for as long as someone lies in it, and a built-in bunk has no other (it must have
        // exactly one child, the sleep position, per GPButtonBed), so its mattress is part of the boat. Raycast is the
        // seat probe, which also looks at a boat's walking copy and leaves out the player's own frozen controller and
        // view. A bed item (ShipItemBed, the Kemy beds) is found the same way through its other colliders.
        //
        // Measured once per bed and kept relative to the bed's sleep position, which the game pins the view to: the bed
        // does not change shape while someone lies in it, and the head moves a little with the view, so the lift is
        // worked out from the current head each call. The casts start from where the head WILL be, worked out from the
        // sleep position, not from the view: on the frame the bed is clicked the game has not moved the view into it
        // yet, and a measurement taken from beside the bed would be kept for every later rest in it.
        //
        // A top the body could only reach by lifting more than MaxBedLift is not the mattress (a bed item's click box over
        // its headboard, a shelf), so it is passed over and the cast goes on down, where before it was taken and the body
        // floated at the full lift. So is another item's click box: a bottle or a crate lying on the bunk is not the bed.
        // A placed bed item's own trigger stays, since it is how its mattress is found at all.
        private const float BackBelowHead = 0.11f;
        private const float HeadBelowSleepPos = 0.08f;
        private const float MaxBedLift = 0.35f;
        private static Transform _liftBed;
        private static bool _liftFound;
        private static float _topAboveSleepPos;

        private static float BedLift(Transform bed, Vector3 head, Vector3 along, Vector3 up)
        {
            Transform sleepPos = bed.childCount > 0 ? bed.GetChild(0) : bed;
            if (bed != _liftBed)
            {
                _liftBed = bed;
                _liftFound = false;
                var tops = new List<float>();
                Vector3 restHead = sleepPos.position - up * HeadBelowSleepPos - along * 0.03f;   // as TryGetLying places it
                float highestTop = MaxBedLift - BackBelowHead - HeadBelowSleepPos;   // above the sleep position
                var bedItem = bed.GetComponentInParent<ShipItem>();
                System.Func<Collider, Vector3, bool> notMattress = (c, point) =>
                    Vector3.Dot(point - sleepPos.position, up) > highestTop + 0.01f
                    || (c.isTrigger && (bedItem == null || c.GetComponentInParent<ShipItem>() != bedItem));
                // Under the shoulders, the hips and the knees, which keeps the head and foot boards out of it. From 0.3 m
                // above the head, below any canopy or upper bunk, which a cast from higher up would take for the bed.
                foreach (float d in new[] { 0.35f, 0.8f, 1.2f })
                {
                    Hit hit;
                    if (Raycast(restHead + along * d + up * 0.3f, -up, 0.9f, null, out hit, notMattress))
                        tops.Add(Vector3.Dot(hit.Point - sleepPos.position, up));
                }
                if (tops.Count > 0)
                {
                    tops.Sort();
                    _topAboveSleepPos = tops[tops.Count / 2];
                    _liftFound = true;
                }
                Plugin.Log.LogInfo($"[Seating] bed '{bed.name}': " + (_liftFound
                    ? $"top {_topAboveSleepPos:F2} m from the sleep position ({tops.Count} of 3 casts hit), lift " +
                      $"{Mathf.Clamp(Vector3.Dot(sleepPos.position + up * _topAboveSleepPos - head, up) + BackBelowHead, 0f, MaxBedLift):F2} m"
                    : "no surface under the body, not lifted"));
            }
            if (!_liftFound) return 0f;
            float top = Vector3.Dot(sleepPos.position + up * _topAboveSleepPos - head, up);
            return Mathf.Clamp(top + BackBelowHead, 0f, MaxBedLift);
        }

        // ---- per frame ---------------------------------------------------------------------------------

        private void Update()
        {
            _tickFrame = Time.frameCount;
            try
            {
                if (!GameState.playing || Refs.observerMirror == null || Refs.charController == null)
                {
                    if (_seat != null || _rising) FinishStand();
                    _seat = null;
                    _heat = _smoke01 = _fire01 = _steam01 = 0f;
                    _burnUntil = 0f;
                    return;
                }
                if (HotSeat()) return;
                if (_rising) { Rise(); return; }

                bool keys = !GameState.inCursorMenu && !GameState.sleeping;   // no standing up or swinging legs while passed out
                if (_seat == null)
                {
                    WatchStranded();
                    if (keys && SeatingTuning.Enabled.Value && SitKeyDown()) TrySitHere();
                    return;
                }

                TrackSeatedHold();
                string why = StillSeatedReason();
                if (why != null)
                {
                    Plugin.Log.LogInfo("[Seating] stood up: " + why);
                    // Taking hold of the wheel, a winch or the pump eases the view up, and so does one worked from the
                    // seat drifting out of reach. A sail pusher or a mouse-held control stands at once, so a co-op
                    // guest's push is not held off by the rise (co-op reads a switched-off controller as not pushing).
                    bool smooth = (why == TookControl || _reachLost) && LocalInteraction.StickyControl(LocalInteraction.Pointer) != null;
                    _reachLost = false;
                    StandUp(smooth);
                    return;
                }
                // A hand-back the patch did not see (a mod writing the enabled flags itself) ended whatever held the
                // controls: drop the count and take them back.
                if (Refs.charController.enabled)
                {
                    if (_heldElsewhere > 0) RetakeSeatEyeNextFrame();
                    _heldElsewhere = 0;
                    SetControls(false);
                    Plugin.Log.LogInfo("[Seating] took the controls back: handed back while sitting");
                }
                // Working a tiller or another mod's control from the seat uses the movement keys, so they do not stand you up then.
                if (keys && !_holdUsesKeys && (GameInput.GetKeyDown(InputName.MoveUp) || GameInput.GetKeyDown(InputName.MoveDown) ||
                             GameInput.GetKeyDown(InputName.MoveLeft) || GameInput.GetKeyDown(InputName.MoveRight) ||
                             GameInput.GetKeyDown(InputName.Jump)))
                {
                    StandUp(true);
                    return;
                }
                if (keys && !_holdUsesKeys && SitKeyDown())
                {
                    if (_seat.Spar) ToggleSpar();
                    else if (_seat.Edge) TrySwingLegs();
                    else if (_seat.Floor) NextFloorPose();
                }
                if (_seat != null) WatchTable();
                if (_seat != null)
                {
                    ClearCrouch();
                    // Whatever held the controls during the seat handed them back a frame ago or more: take the camera's place
                    // on its mount again, wherever that left it (Three Sheets' physical fall leaves it 0.3 m down), so the
                    // view is back at the seat.
                    if (_retakeSeatEye && _heldElsewhere == 0 && Time.frameCount > _retakeSeatEyeFrame) TakeSeatEye(Refs.observerMirror.transform);
                    Pin();
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("[Seating] " + e);
                _seat = null;
                ClearSeatedControl();
                if (_controlTaken || _rising) FinishStand();
            }
        }

        /// <summary>
        /// Whether the sit key went down this frame. Read from the keyboard the way the camera keys are, since
        /// this is a key pressed with the movement keys held, which is what KeyboardShortcut.IsDown refuses.
        ///
        /// The game's own crouch key wins if the two are the same key. The game toggles crouching on every press,
        /// sitting or not, so sharing a key sat the player down on what they meant as a crouch, and a press made on
        /// the seat left them crouched when they stood, with no key that seemed to undo it.
        /// </summary>
        private bool SitKeyDown()
        {
            KeyboardShortcut shortcut = SeatingTuning.SitKey.Value;
            KeyCode main = shortcut.MainKey;
            if (main == KeyCode.None || !Input.GetKeyDown(main)) return false;
            foreach (KeyCode k in shortcut.Modifiers)
                if (!Input.GetKey(k)) return false;
            if (main == GameInput.GetKeyCode(InputName.Crouch, false, false) || main == GameInput.GetKeyCode(InputName.Crouch, true, false))
            {
                if (!_sitKeyClashSaid)
                {
                    _sitKeyClashSaid = true;
                    Hint("The sit key is also your crouch key. Set a different SitKey in the F1 menu.");
                }
                return false;
            }
            return true;
        }

        private bool _sitKeyClashSaid;
        private PlayerCrouching _crouching;

        /// <summary>
        /// Not crouching. The game keeps toggling its crouch while the player sits, and the seat ignores it, so without this a
        /// crouch key pressed on the seat only shows on standing up.
        /// </summary>
        private void ClearCrouch()
        {
            if (_crouching == null && Refs.ovrCameraRig != null) _crouching = Refs.ovrCameraRig.GetComponent<PlayerCrouching>();
            if (_crouching != null) CrouchingRef(_crouching) = false;
        }

        /// <summary>
        /// Sitting on a lit stove: after a few seconds the pants smoke, a few more and they catch fire, and a few more
        /// with them burning throws the player off the stove with a hop, still burning a little while. Water puts it
        /// out. Rain, out from under a roof, slows the heating, turns the smoke to steam, and burns out a fire sooner.
        /// True on the frame the player is thrown off, which ends that frame's seating update.
        /// </summary>
        private bool HotSeat()
        {
            float dt = Time.deltaTime;
            // GameState.rainIntensity runs 0 to 10 (the game's rain sounds peak at 4, 7 and 10); heavy rain counts fully.
            float wet = GameState.indoors ? 0f : Mathf.Clamp01(GameState.rainIntensity / 8f);
            if (_hopOwed && Refs.charController.enabled && Refs.ovrController != null)
            {
                _hopOwed = false;
                MoveThrottleRef(Refs.ovrController) += Vector3.up * (Refs.ovrController.transform.lossyScale.y * Refs.ovrController.JumpForce * 1.4f);
            }

            if (Time.time < _burnUntil) _burnUntil -= dt * wet * RainBurnsOutFaster;
            bool burning = Time.time < _burnUntil;
            if (burning && PlayerSwimming.swimming)
            {
                _burnUntil = 0f;
                burning = false;
                Plugin.Log.LogInfo("[Seating] the water put the fire out");
            }

            bool onStove = _seat != null && SeatingTuning.StovesBurn.Value && IsLitStove(_seat.Item);
            _heat = onStove ? _heat + dt * Mathf.Lerp(1f, RainHeatingFloor, wet) : Mathf.Max(0f, _heat - dt * 2f);
            if (!onStove && _heat <= 0f) _smokeHinted = false;

            bool thrown = false;
            if (onStove && _heat >= IgniteAfterSeconds)
            {
                if (!burning) Plugin.Log.LogInfo("[Seating] sat on a lit stove too long: pants on fire");
                // Burning for as long as they stay on it, and a while after.
                _burnUntil = Time.time + BurnSeconds;
                burning = true;
                if (_heat >= ThrowAfterSeconds)
                {
                    _heat = 0f;
                    _smokeHinted = false;
                    Plugin.Log.LogInfo("[Seating] jumped off the stove");
                    StandUp(false);
                    _hopOwed = Refs.charController.enabled;   // no delayed hop when a held control or a blackout keeps the controls
                    thrown = true;
                }
            }
            else if (onStove && _heat >= SmokeAfterSeconds && !_smokeHinted)
            {
                _smokeHinted = true;
                Plugin.Log.LogInfo("[Seating] pants smoking");
            }

            float smoke = burning ? 1f : Mathf.Clamp01((_heat - SmokeAfterSeconds) / (IgniteAfterSeconds - SmokeAfterSeconds));
            // Rain steams off the heat well before anything smokes, and takes the place of most of the smoke.
            float steam = burning ? wet : wet * Mathf.Clamp01(_heat / SmokeAfterSeconds);
            smoke *= 1f - 0.7f * wet;
            _smoke01 = Mathf.MoveTowards(_smoke01, smoke, dt * 2f);
            _steam01 = Mathf.MoveTowards(_steam01, steam, dt * 2f);
            _fire01 = burning ? Mathf.Clamp01((_burnUntil - Time.time) / 1f) : 0f;
            return thrown;
        }

        private bool IsLitStove(PickupableItem item)
        {
            if (item == null || !(item is ShipItemStove)) return false;
            if (_stoveFuelOf != item)
            {
                _stoveFuelOf = item;
                _stoveFuel = item.GetComponentsInChildren<StoveFuelTrigger>(true);
            }
            for (int i = 0; i < _stoveFuel.Length; i++)
                if (_stoveFuel[i] != null && CurrentFuelRef(_stoveFuel[i]) > 0) return true;
            return false;
        }

        /// <summary>Why the player can no longer be sitting, or null if they still can.</summary>
        private string StillSeatedReason()
        {
            var s = _seat;
            if (s.Anchor == null || !s.Anchor.gameObject.activeInHierarchy) return "the seat is gone";
            // Passing out or a tavern room outside a bed pins nothing and moves nothing (Sleep.FallAsleep), so the player
            // sleeps where they sit.
            if (GameState.inBed || GameState.recovering || GameState.currentShipyard != null) return "the game took over";
            if (GameState.currentBoat != s.AboardBoat || (s.OnBoat && Refs.observerMirror.transform.parent != s.Anchor)) return "no longer aboard that boat";
            if (ControllerMoved(s)) return "something moved the player";
            if (s.Item != null && s.Item.held != null) return "the chair was picked up";
            if (s.Item != null && Seating.IsChair(s.Item as ShipItem) && Vector3.Dot(s.Item.transform.TransformDirection(Vector3.forward), Vector3.up) < 0.6f) return "the chair tipped over";
            if (PlayerSwimming.swimming) return "in the water";
            // A control worked from the seat that has drifted out of reach and stayed there: the boat heeled, the
            // crate slid or turned under the player, a shipyard rebuild moved the winch.
            if (_seatedControl != null && _outOfReachFor >= OutOfReachSeconds)
            {
                _reachLost = true;
                return _lastOffFacing > MaxOffFacingDeg + FacingSlackDeg
                    ? FacingLost + $" ({_lastOffFacing:F0} degrees round)"
                    : ReachLost + $" ({_lastNeed:F2} m)";
            }
            // Something else handing the controls back is not a reason: the patch keeps those hand-backs while seated.
            Transform control;
            var kind = PlayerModel.GetLocalControl(out control);
            // A rope hauled by hand (Hand Over Hand) comes to the hands wherever they are, so it is worked from the seat too.
            if (kind != InteractionKind.None && control != _seatedControl && kind != InteractionKind.Haul && kind != InteractionKind.Coil
                && !(kind == InteractionKind.Helm && RotorSpecs.IsTiller(control))) return TookControl;
            return null;
        }

        /// <summary>
        /// A tiller can be steered from a seat, the way a small boat is sailed, and so can another mod's sticky control
        /// this mod has no pose for (HMS Leopard's oars, the Realistic Skies telescope), which reads the movement keys
        /// too. A stock ship's wheel, winch, anchor winch or bilge pump joins them whenever its handles are within
        /// reach of the seated body. The game takes the controls when such a control is taken hold of and hands them
        /// back when it is let go; the seat keeps that hand-back, so the player stays sitting.
        /// </summary>
        private void TrackSeatedHold()
        {
            Transform control;
            var kind = PlayerModel.GetLocalControl(out control);
            bool tiller = kind == InteractionKind.Helm && RotorSpecs.IsTiller(control);
            var sticky = LocalInteraction.StickyControl(LocalInteraction.Pointer);
            bool modded = kind == InteractionKind.None && sticky != null && sticky.isActiveAndEnabled;
            // A stock control is held on a sticky click or, under the game's steer-with-mouse and winches-with-mouse
            // settings, with the button down, where the game keeps it in clickedButton. Both are worked from the seat.
            var held = sticky != null ? sticky : LocalInteraction.ClickedControl(LocalInteraction.Pointer);
            bool stock = false;
            if (!tiller && !modded && (kind == InteractionKind.Helm || kind == InteractionKind.Crank)
                && held != null && held.isActiveAndEnabled && held.transform == control)
            {
                if (control == _seatedControl) stock = true;
                else if (TakeControlFromSeat(control)) { _seatedControl = control; _outOfReachFor = 0f; stock = true; }
            }
            if (!stock && _seatedControl != null) { _seatedControl = null; _outOfReachFor = 0f; }
            if (stock) TrackReachBand(control);

            bool hold = tiller || modded || stock;
            if (!hold && _holdingFromSeat)
            {
                // Not a let-go when another control was taken instead: that stands the player up and says so.
                if (kind == InteractionKind.None) Plugin.Log.LogInfo("[Seating] let go, still seated");
                if (Refs.charController.enabled) SetControls(false);
            }
            else if (hold && !_holdingFromSeat && !stock)
            {
                Plugin.Log.LogInfo(tiller ? "[Seating] steering a tiller from the seat" : "[Seating] working '" + sticky.name + "' from the seat");
            }
            _holdingFromSeat = hold;
            _holdUsesKeys = hold && sticky != null;
        }

        /// <summary>
        /// Whether a stock wheel, winch or pump just taken hold of can be worked from where the player sits: its
        /// handles have to be within the seated body's reach and not round behind the seat. Decided once, on the
        /// frame the hold starts. Anything that cannot be measured keeps the old path and stands the player up.
        /// </summary>
        private bool TakeControlFromSeat(Transform control)
        {
            var s = _seat;
            if (s == null) return false;

            float need, limit, offFacing;
            if (!MeasureSeatedReach(control, out need, out limit, out offFacing))
            {
                Plugin.Log.LogInfo("[Seating] took a control: no body to measure the reach from");
                return false;
            }
            // Behind the seat but near enough: the body turns to the control rather than getting up for it.
            if (offFacing > MaxOffFacingDeg && need <= limit + TurnToControlSlackMeters && TurnSeatToward(control))
            {
                if (!MeasureSeatedReach(control, out need, out limit, out offFacing))
                {
                    Plugin.Log.LogInfo("[Seating] took a control: no body to measure the reach from");
                    return false;
                }
            }
            _lastNeed = need;
            _lastOffFacing = offFacing;
            if (need > limit)
            {
                Plugin.Log.LogInfo($"[Seating] out of reach: '{control.name}' grip {need:F2} m away, reach {limit:F2} m");
                return false;
            }
            if (offFacing > MaxOffFacingDeg)
            {
                Plugin.Log.LogInfo($"[Seating] out of reach: '{control.name}' is {offFacing:F0} degrees round from the way the seat faces");
                return false;
            }
            Plugin.Log.LogInfo($"[Seating] working {ControlName(control)} from the seat: grip {need:F2} m away, reach {limit:F2} m");
            return true;
        }

        /// <summary>
        /// Turn a ledge or floor seat toward a control behind it: on a ledge the legs swing over to the far side if there is
        /// one, as the sit key does, and otherwise the body turns on the spot to the nearest facing the control can be
        /// worked from. The view stays where it is, because the player is already looking at what they just took hold of.
        /// Chairs and spars stay as they are: they have one way to face. True if the seat moved.
        /// </summary>
        private bool TurnSeatToward(Transform control)
        {
            var s = _seat;
            if (s == null || (!s.Edge && !s.Floor) || s.Spar) return false;
            float need, limit, offFacing;
            bool swung = s.Edge && TrySwingLegs(false);
            if (swung)
            {
                Plugin.Log.LogInfo($"[Seating] swung round to face {ControlName(control)}");
                if (MeasureSeatedReach(control, out need, out limit, out offFacing) && need <= limit && offFacing <= MaxOffFacingDeg)
                    return true;
            }

            var body = PlayerModel.Body;
            Vector3 hips, forward;
            SeatPose pose;
            float floorY;
            if (body == null || !TryGetSeat(out hips, out forward, out pose, out floorY)) return swung;
            Vector3 toControl = Flat(control.position - hips);
            float side = toControl.sqrMagnitude > 1e-4f && Vector3.SignedAngle(forward, toControl, Vector3.up) < 0f ? -1f : 1f;
            // Tried against the reach test itself, which measures to where the hand ends up rather than to the control's
            // center. From 30 degrees: anything less the body takes for the boat turning under it and snaps to at once.
            for (float turn = 30f; turn <= 180f; turn += 15f)
                for (int way = 0; way < 2; way++)
                {
                    float signed = way == 0 ? side * turn : -side * turn;
                    Vector3 facing = Quaternion.AngleAxis(signed, Vector3.up) * forward;
                    if (!body.TryMeasureSeatedReach(control, hips, facing, out need, out limit, out offFacing)) return swung;
                    if (need > limit || offFacing > MaxOffFacingDeg - TurnedFacingMarginDeg) continue;
                    Reface(forward, facing, false);
                    s.LocalForward = s.Anchor.InverseTransformDirection(facing);
                    ProbeLegsAfterTurn(s, facing);
                    Plugin.Log.LogInfo($"[Seating] turned {signed:F0} degrees on the seat toward {ControlName(control)}");
                    return true;
                }
            return swung;
        }

        /// <summary>
        /// The legs for a seat that has turned on the spot: down to what is now in front of it, or hanging where nothing
        /// is in reach. Where the ledge itself carries on that way there is nothing new to go by, so they stay as they were.
        /// </summary>
        private void ProbeLegsAfterTurn(Seat s, Vector3 facing)
        {
            Vector3 surface = s.Anchor.TransformPoint(s.LocalSurface);
            Hit floor;
            bool hit = RaycastDown(surface + facing * 0.45f + Vector3.up * 0.02f, 6f, s.Ignore, out floor);
            float below = hit ? surface.y - floor.Point.y : 99f;
            if (below < 0.15f) return;
            s.Pose = below > LegReach ? SeatPose.Dangle : SeatPose.FeetDown;
            s.FloorBelow = Mathf.Min(below, 6f);
        }

        /// <summary>
        /// Watch a latched control for the boat heeling, the seat sliding or turning, or a rebuild taking it out of
        /// reach or round behind the shoulder. Both bands are the ones the hold was granted on with slack added, so
        /// anything nearer leaves the arms to stretch and fall short, which is how every other overreach in this mod
        /// already looks, and a slow drift across a band cannot bounce a player off a seat.
        /// </summary>
        private void TrackReachBand(Transform control)
        {
            float need, limit, offFacing;
            if (!MeasureSeatedReach(control, out need, out limit, out offFacing))
            {
                _outOfReachFor = 0f;   // nothing to measure: keep the seat rather than guess
                return;
            }
            _lastNeed = need;
            _lastOffFacing = offFacing;
            if (need > limit + ReachSlackMeters || offFacing > MaxOffFacingDeg + FacingSlackDeg)
                _outOfReachFor += Time.unscaledDeltaTime;
            else _outOfReachFor = 0f;
        }

        /// <summary>
        /// How far the body would have to reach for a control from the seat it has this frame, how far it can reach
        /// sitting there, and how far round from the seat's facing the control lies. False without a fitted body.
        /// </summary>
        private bool MeasureSeatedReach(Transform control, out float need, out float limit, out float offFacingDeg)
        {
            need = 0f;
            limit = 0f;
            offFacingDeg = 0f;
            var body = PlayerModel.Body;
            if (body == null) return false;
            Vector3 hips, forward;
            SeatPose pose;
            float floorY;
            if (!TryGetSeat(out hips, out forward, out pose, out floorY)) return false;
            return body.TryMeasureSeatedReach(control, hips, forward, out need, out limit, out offFacingDeg);
        }

        /// <summary>The wheel by its job, anything else by its object's name.</summary>
        private static string ControlName(Transform control)
        {
            return control.GetComponent<GPButtonSteeringWheel>() != null ? "the wheel" : "'" + control.name + "'";
        }

        /// <summary>Forget the control worked from the seat, wherever the seat itself ends.</summary>
        private void ClearSeatedControl()
        {
            _seatedControl = null;
            _outOfReachFor = 0f;
            _reachLost = false;
            _lastOffFacing = 0f;
        }

        /// <summary>
        /// Keep the view at seat height. The observer is moved so the camera lands on the seated eye point, which
        /// covers the camera rig's own offset whatever it is. While settling, the view eases down from where it
        /// was; sitting down turns it to face the way the seat faces, and swinging round turns it by the swing.
        /// </summary>
        private void Pin()
        {
            var s = _seat;
            Transform observer = Refs.observerMirror.transform;

            Vector3 surface = s.Anchor.TransformPoint(s.LocalSurface);
            Vector3 forward = Flat(s.Anchor.TransformDirection(s.LocalForward));
            Vector3 seated = surface + Vector3.up * SeatingTuning.EyeAboveSeat.Value + forward * 0.05f;

            float t = Smooth01((Time.time - _sitTime) / Mathf.Max(0.05f, SeatingTuning.SettleSeconds.Value));

            // Turn first, then place: the eye is not on the observer's axis, so turning the observer swings the eye
            // round, and placing afterwards keeps the eye where it belongs rather than circling it.
            if (_settleYaw && t < 1f)
            {
                Vector3 e = observer.localEulerAngles;
                observer.localEulerAngles = new Vector3(e.x, Mathf.LerpAngle(_startYaw, _targetYaw, t), e.z);
            }
            if (Mathf.Abs(_turnGoal - _turnDone) > 0.01f || Mathf.Abs(_turnVel) > 0.01f)
            {
                float before = _turnDone;
                _turnDone = Mathf.SmoothDamp(_turnDone, _turnGoal, ref _turnVel, 0.16f, 900f, Time.deltaTime);
                Vector3 e = observer.localEulerAngles;
                observer.localEulerAngles = new Vector3(e.x, e.y + (_turnDone - before), e.z);
            }
            else
            {
                _turnGoal = _turnDone = 0f;
                _turnVel = 0f;
            }

            Vector3 target = t < 1f ? Vector3.Lerp(s.Anchor.TransformPoint(_startEyeLocal), seated, t) : seated;
            // From the eye's place on the BODY, never from the camera itself: the orbit camera takes the eye camera
            // away to its own rig (BoatCamera.SwitchOn reparents it) and follows the body, so pinning to the
            // camera there flung the player further every frame, into the sea.
            Vector3 correction = target - EyeWorld(observer);
            // A seat never needs a big jump once settled (the observer rides the boat with the seat). One means
            // something else is moving the player or the camera, and chasing it is how a player ends up in the
            // sea, so stand up instead.
            if (t >= 1f && correction.sqrMagnitude > 1.5f * 1.5f)
            {
                Plugin.Log.LogWarning($"[Seating] stood up: the view was {correction.magnitude:F1} m from the seat");
                StandUp(false);
                return;
            }
            // Settled, the observer ends up the head rig's height (about a meter) from the seated eye, however the boat
            // heels or the world shifts. Farther than 4 m means the rig is being carried off a little every frame, which
            // the check above never sees, so stand up rather than follow it.
            Vector3 pinned = observer.position + correction;
            if (t >= 1f && (pinned - seated).sqrMagnitude > 4f * 4f)
            {
                Plugin.Log.LogWarning($"[Seating] stood up: the body would have been {(pinned - seated).magnitude:F1} m from the seat");
                StandUp(false);
                return;
            }
            observer.position = pinned;
        }

        // ---- sitting down ------------------------------------------------------------------------------

        /// <summary>Right-clicked a chair that is set down. Called from the ShipItem.OnAltActivate patch.</summary>
        internal void TrySitOnChair(ShipItem chair)
        {
            if (!SeatingTuning.Enabled.Value || _seat != null || _rising) return;
            string why = CannotSitReason();
            if (why != null) { Hint(why); return; }
            if (Vector3.Dot(chair.transform.TransformDirection(Vector3.forward), Vector3.up) < 0.85f) { Hint("The chair has to be standing up."); return; }

            // The game's chairs are modeled Z-up with their colliders ending at the seat, so a ray down onto the
            // chair's own colliders finds the seat whatever the chair's shape, a backrest included.
            RaycastHit top;
            if (!RaycastOwnColliders(chair.transform, chair.transform.position + Vector3.up * 0.8f, 1.6f, out top)) { Hint("Could not find the seat."); return; }

            Vector3 feet = Feet();
            Vector3 forward = ChairFacing(chair, top.point, feet);
            Vector3 surface = top.point - forward * (HasBackrest(chair) ? 0.04f : 0f);

            Hit floor;
            float below = RaycastDown(surface + forward * 0.35f + Vector3.up * 0.02f, 3f, chair.transform, out floor) ? surface.y - floor.Point.y : 99f;
            if (!HasHeadroom(surface, chair.transform)) { Hint("No room to sit there."); return; }

            var s = new Seat
            {
                Anchor = chair.transform,
                Item = chair,
                Ignore = chair.transform,
                LocalSurface = chair.transform.InverseTransformPoint(surface),
                LocalForward = chair.transform.InverseTransformDirection(forward),
                Pose = below > LegReach ? SeatPose.Dangle : SeatPose.FeetDown,
                FloorBelow = Mathf.Min(below, 3f),
            };
            Sit(s, "a chair ('" + chair.name + "')");
        }

        /// <summary>
        /// The sit key: sit on what is being looked at, if it is at seat height. On a ledge the player sits on the
        /// edge nearest where they stand, facing back toward it, with the legs over that edge; feet rest on the
        /// floor if it is near enough, otherwise the legs dangle. A spar is straddled or sat on sideways.
        /// </summary>
        private void TrySitHere()
        {
            _tryContext = null;
            string why = CannotSitReason();
            if (why != null) { Hint(why); return; }
            Transform eye = EyeTransform();
            if (eye == null) return;

            Hit hit;
            if (!Raycast(eye.position, eye.forward, 2.4f, null, out hit))
            {
                LogWhatTheRayPassed(eye.position, eye.forward, 2.4f);
                Hint("Nothing to sit on there.");
                return;
            }

            _tryContext = Describe(hit);
            // A chair looked at with the sit key sits the same way as right-clicking it.
            var item = hit.Walk ? null : hit.Collider.GetComponentInParent<ShipItem>();
            if (item != null && item.sold && item.held == null && IsChair(item)) { TrySitOnChair(item); return; }
            if (!hit.Walk && item == null && TrySitOnPropChair(hit.Collider)) return;

            Vector3 feet = Feet();
            Vector3 top;
            Hit on;
            if (hit.Normal.y > LevelNormal) { top = hit.Point; on = hit; }
            else
            {
                // Looking at the side of a rail, a crate or a spar: find its top just past the face.
                Vector3 into = Flat(-hit.Normal);
                if (!RaycastDown(hit.Point + into * 0.05f + Vector3.up * 1.2f, 1.5f, null, out on) || on.Normal.y < 0.3f) { Hint("Nothing level to sit on there."); return; }
                top = on.Point;
            }

            float height = top.y - feet.y;
            _tryContext = $"{Describe(on)}, {height:F2} m up";
            SparShape spar;
            if (height > -0.45f && height <= MaxSeatHeight && FindSpar(top, out spar))
            {
                TrySitOnSpar(spar, on, feet, eye, height);
                return;
            }
            if (on.Normal.y < LevelNormal) { Hint("Nothing level to sit on there."); return; }

            if (height < 0.2f)
            {
                // Looking at the floor, or something about as low: sit on the edge of it if there is a drop just
                // past where the player looks (a dock, a roof, the top of a wall), otherwise on the floor where they stand.
                if (height < -0.3f) { Hint("Too low to sit on."); return; }
                if (TrySitOnLedgeAhead(on, top, eye)) return;
                TrySitOnFloor(eye);
                return;
            }
            if (height > MaxSeatHeight) { Hint("Too high to sit on."); return; }

            Transform anchor = AnchorFor(on);
            Transform ignore = on.Collider.transform;

            // Face back toward where the player stands, and find the edge on that side.
            Vector3 toward = Flat(feet - top);
            if (toward.sqrMagnitude < 1e-4f) toward = Flat(-eye.forward);
            // Furniture is modeled square to its own axes, so a bench or a crate is faced straight on. A slatted
            // bench's gaps leave SquareToEdge nothing steady to measure.
            bool squared = SnapToPropAxis(on, ref toward);
            Vector3 edge;
            if (!FindEdge(top, toward, 0.9f, out edge)) { Hint("No edge to sit on there."); return; }
            // Square up to the edge: find it again a little to each side, and face straight out from the line
            // through the two, on the player's side. Without this the facing is whatever angle the player happened
            // to be looking from.
            Vector3 square;
            if (!squared && SquareToEdge(top, toward, out square))
            {
                Vector3 squaredEdge;
                if (FindEdge(top, square, 0.9f, out squaredEdge)) { toward = square; edge = squaredEdge; }
            }

            Vector3 surface = SeatBack(edge, toward, top.y);
            if (!HasWidth(surface, toward, top.y)) { Hint("Too narrow to sit on."); return; }
            if (!HasHeadroom(surface, ignore)) { Hint("No room to sit there."); return; }

            Hit floor;
            float below = RaycastDown(edge + toward * 0.30f + Vector3.up * 0.02f, 6f, ignore, out floor) ? top.y - floor.Point.y : 99f;

            var s = new Seat
            {
                Anchor = anchor,
                OnBoat = on.Walk,
                Ignore = ignore,
                // Sitting on a crate or barrel: picking it up stands you up, same as a chair.
                Item = on.Walk ? null : on.Collider.GetComponentInParent<PickupableItem>(),
                LocalSurface = anchor.InverseTransformPoint(surface),
                LocalForward = anchor.InverseTransformDirection(toward),
                LocalEdge = anchor.InverseTransformPoint(edge),
                Edge = true,
                Pose = below > LegReach ? SeatPose.Dangle : SeatPose.FeetDown,
                FloorBelow = Mathf.Min(below, 6f),
            };
            Sit(s, $"{Describe(on)}, {height:F2} m up");
        }

        /// <summary>
        /// The game's own furniture in towns (the tavern's 'furniture chair M', 'furniture chair E'): one convex
        /// collider round the whole chair, backrest included, so there is no seat surface for a ray to find. The meshes
        /// are modeled like the shop chairs: Z up, origin at the seat, backrest on local -Y. So the seat is placed from
        /// the mesh, facing away from a backrest if the chair has one and toward the player if not. True when the
        /// collider is one of these chairs, whether or not the player could sit.
        /// </summary>
        private bool TrySitOnPropChair(Collider c)
        {
            Transform t = c.transform;
            if (!IsChairName(t.name)) return false;
            var filter = t.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return false;
            if (Vector3.Dot(t.forward, Vector3.up) < 0.85f) return false;   // not stood up the modeled way: leave it to the ledge rules

            Bounds b = filter.sharedMesh.bounds;
            float seatZ = Mathf.Min(b.max.z, 0.03f);
            bool backrest = b.max.z > seatZ + 0.3f;
            Vector3 surface = t.TransformPoint(new Vector3(b.center.x, b.center.y + (backrest ? 0.03f : 0f), seatZ));
            Vector3 feet = Feet();
            float height = surface.y - feet.y;
            _tryContext = $"furniture '{t.name}', {height:F2} m up{(backrest ? ", backrest" : "")}";
            if (height < 0.15f || height > 0.9f) { Hint("Can't reach that seat from here."); return true; }

            Vector3 forward = backrest ? Flat(t.TransformDirection(Vector3.up)) : NearestAxis(t, Flat(feet - surface));
            if (forward.sqrMagnitude < 1e-4f) forward = Flat(t.TransformDirection(Vector3.up));

            Hit floor;
            float below = RaycastDown(surface + forward * 0.35f + Vector3.up * 0.02f, 3f, t, out floor) ? surface.y - floor.Point.y : 99f;
            if (!HasHeadroom(surface, t, true)) { Hint("No room to sit there."); return true; }

            var s = new Seat
            {
                Anchor = t,
                Ignore = t,
                LocalSurface = t.InverseTransformPoint(surface),
                LocalForward = t.InverseTransformDirection(forward),
                Pose = below > LegReach ? SeatPose.Dangle : SeatPose.FeetDown,
                FloorBelow = Mathf.Min(below, 3f),
            };
            Sit(s, $"a furniture chair ('{t.name}'{(backrest ? ", backrest" : "")})");
            return true;
        }

        private static bool IsChairName(string name)
        {
            return name.IndexOf("chair", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("stool", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Face a piece of furniture straight on: turn <paramref name="dir"/> onto the nearest of the object's own level
        /// axes, if one is within 40 degrees. Only for things in the visible world of furniture size; a boat's walking
        /// copy, the hull, terrain and whole buildings keep the measured edge.
        /// </summary>
        private static bool SnapToPropAxis(Hit on, ref Vector3 dir)
        {
            var c = on.Collider;
            if (on.Walk || c == null || c.GetType().Name == "TerrainCollider" || c.gameObject.layer == 12) return false;
            Vector3 size = c.bounds.size;
            if (size.x > 4f || size.z > 4f) return false;
            Vector3 axis = NearestAxis(c.transform, dir);
            if (axis.sqrMagnitude < 1e-4f || Vector3.Angle(axis, dir) > 40f) return false;
            dir = axis;
            return true;
        }

        /// <summary>The object's level axis (any of its six, flattened) pointing nearest <paramref name="dir"/>.</summary>
        private static Vector3 NearestAxis(Transform t, Vector3 dir)
        {
            Vector3 best = Vector3.zero;
            float bestDot = float.MinValue;
            Vector3[] axes = { t.right, -t.right, t.up, -t.up, t.forward, -t.forward };
            for (int i = 0; i < axes.Length; i++)
            {
                Vector3 a = axes[i];
                a.y = 0f;
                if (a.sqrMagnitude < 0.25f) continue;   // mostly vertical: not a way to face
                a.Normalize();
                float d = Vector3.Dot(a, dir);
                if (d > bestDot) { bestDot = d; best = a; }
            }
            return best;
        }

        /// <summary>
        /// Standing on something and looking down at its edge (the end of a dock, a cabin roof, the top of a wall):
        /// sit on that edge facing out, legs over the drop. False when there is no edge near where the player looks,
        /// or the drop past it is only a step, which leaves it to floor sitting.
        /// </summary>
        private bool TrySitOnLedgeAhead(Hit on, Vector3 top, Transform eye)
        {
            Vector3 look = Flat(eye.forward);
            if (look.sqrMagnitude < 1e-4f) return false;
            bool squared = SnapToPropAxis(on, ref look);
            Vector3 edge;
            if (!FindEdge(top, look, 0.7f, out edge)) return false;
            Vector3 square;
            if (!squared && SquareToEdge(top, look, out square))
            {
                Vector3 squaredEdge;
                if (FindEdge(top, square, 0.7f, out squaredEdge)) { look = square; edge = squaredEdge; }
            }

            Transform ignore = on.Collider.transform;
            Hit floor;
            float below = RaycastDown(edge + look * 0.25f + Vector3.up * 0.05f, 6f, ignore, out floor) ? top.y - floor.Point.y : 99f;
            if (below < 0.35f) return false;

            Vector3 surface = SeatBack(edge, look, top.y);
            if (!HasWidth(surface, look, top.y)) return false;
            if (!HasHeadroom(surface, ignore)) { Hint("No room to sit there."); return true; }

            Transform anchor = AnchorFor(on);
            var s = new Seat
            {
                Anchor = anchor,
                OnBoat = on.Walk,
                Ignore = ignore,
                Item = on.Walk ? null : on.Collider.GetComponentInParent<PickupableItem>(),
                LocalSurface = anchor.InverseTransformPoint(surface),
                LocalForward = anchor.InverseTransformDirection(look),
                LocalEdge = anchor.InverseTransformPoint(edge),
                Edge = true,
                Pose = below > LegReach ? SeatPose.Dangle : SeatPose.FeetDown,
                FloorBelow = Mathf.Min(below, 6f),
            };
            Sit(s, $"the edge of {Describe(on)} underfoot, {Mathf.Min(below, 99f):F2} m drop");
            return true;
        }

        /// <summary>
        /// Sit on a spar: straddling it when looking along it, facing the way the player looks, or sideways with the
        /// legs over the side toward the player when looking across it.
        /// </summary>
        private void TrySitOnSpar(SparShape spar, Hit on, Vector3 feet, Transform eye, float height)
        {
            Transform anchor = AnchorFor(on);
            Transform ignore = on.Collider.transform;
            Vector3 surface = spar.Center;
            if (!HasHeadroom(surface, ignore)) { Hint("No room to sit there."); return; }

            Vector3 look = Flat(eye.forward);
            bool straddle = Mathf.Abs(Vector3.Dot(look, spar.Axis)) >= StraddleLookDot;
            var s = new Seat
            {
                Anchor = anchor,
                OnBoat = on.Walk,
                Ignore = ignore,
                Item = on.Walk ? null : on.Collider.GetComponentInParent<PickupableItem>(),
                LocalSurface = anchor.InverseTransformPoint(surface),
                LocalAxis = anchor.InverseTransformDirection(spar.Axis),
                Spar = true,
                SparWidth = spar.Width,
            };
            if (straddle)
            {
                Vector3 forward = Vector3.Dot(look, spar.Axis) >= 0f ? spar.Axis : -spar.Axis;
                s.LocalForward = anchor.InverseTransformDirection(forward);
                s.Pose = SeatPose.Straddle;
                s.FloorBelow = FloorUnder(surface, spar.Across, spar.Width, ignore);
            }
            else
            {
                float side = Vector3.Dot(feet - surface, spar.Across);
                if (Mathf.Abs(side) < 0.05f) side = -Vector3.Dot(look, spar.Across);
                Vector3 forward = side >= 0f ? spar.Across : -spar.Across;
                SideSaddle(s, surface, forward, ignore);
            }
            Sit(s, $"a spar ({(straddle ? "straddling" : "sideways")}, {spar.Width:F2} m across, {Describe(on)}, {height:F2} m up)");
        }

        private static void SideSaddle(Seat s, Vector3 surface, Vector3 forward, Transform ignore)
        {
            Hit floor;
            Vector3 beyond = surface + forward * (s.SparWidth * 0.5f + 0.30f);
            float below = RaycastDown(beyond + Vector3.up * 0.02f, 6f, ignore, out floor) ? surface.y - floor.Point.y : 99f;
            s.LocalForward = s.Anchor.InverseTransformDirection(forward);
            s.LocalEdge = s.Anchor.InverseTransformPoint(surface + forward * (s.SparWidth * 0.5f));
            s.Pose = below > LegReach ? SeatPose.Dangle : SeatPose.FeetDown;
            s.FloorBelow = Mathf.Min(below, 6f);
        }

        /// <summary>The nearer of the drops under either side of a spar, for a straddling body's feet.</summary>
        private static float FloorUnder(Vector3 surface, Vector3 across, float width, Transform ignore)
        {
            float best = 6f;
            for (int side = -1; side <= 1; side += 2)
            {
                Hit floor;
                if (RaycastDown(surface + across * (side * (width * 0.5f + 0.2f)) + Vector3.up * 0.02f, 6f, ignore, out floor))
                    best = Mathf.Min(best, surface.y - floor.Point.y);
            }
            return best;
        }

        /// <summary>
        /// Sitting on a spar, the sit key again: from straddling it, turn to sit with both legs over the side being
        /// looked toward; from sitting sideways, turn back to straddle it, facing along it the way being looked.
        /// </summary>
        private void ToggleSpar()
        {
            var s = _seat;
            Transform eye = EyeTransform();
            if (eye == null) return;
            Vector3 surface = s.Anchor.TransformPoint(s.LocalSurface);
            Vector3 forward = Flat(s.Anchor.TransformDirection(s.LocalForward));
            Vector3 axis = Flat(s.Anchor.TransformDirection(s.LocalAxis));
            Vector3 across = Vector3.Cross(Vector3.up, axis).normalized;
            Vector3 look = Flat(eye.forward);
            if (axis.sqrMagnitude < 1e-4f) return;

            if (s.Pose == SeatPose.Straddle)
            {
                float side = Vector3.Dot(look, across);
                Vector3 newForward = side >= 0f ? across : -across;
                Reface(forward, newForward);
                SideSaddle(s, surface, newForward, s.Ignore);
                Plugin.Log.LogInfo($"[Seating] sat sideways on the spar, {(s.Pose == SeatPose.Dangle ? "dangling" : "feet down")} ({s.FloorBelow:F2} m to the floor)");
            }
            else
            {
                float along = Vector3.Dot(look, axis);
                if (Mathf.Abs(along) < 0.05f) along = Vector3.Dot(forward, axis);
                Vector3 newForward = along >= 0f ? axis : -axis;
                Reface(forward, newForward);
                s.LocalForward = s.Anchor.InverseTransformDirection(newForward);
                s.Pose = SeatPose.Straddle;
                s.FloorBelow = FloorUnder(surface, across, s.SparWidth, s.Ignore);
                Plugin.Log.LogInfo("[Seating] straddled the spar");
            }
        }

        /// <summary>Sit down on the floor where the player stands, facing where they look, legs out in front.</summary>
        private void TrySitOnFloor(Transform eye)
        {
            Vector3 facing = Flat(eye.forward);
            if (facing.sqrMagnitude < 1e-4f) facing = Flat(Refs.observerMirror.transform.forward);
            Hit floor;
            if (!RaycastDown(Feet() + Vector3.up * 0.4f + facing * 0.1f, 0.8f, null, out floor) || floor.Normal.y < LevelNormal)
            {
                Hint("Nothing level to sit on here.");
                return;
            }
            Transform anchor = AnchorFor(floor);
            if (!HasHeadroom(floor.Point, floor.Collider.transform)) { Hint("No room to sit there."); return; }
            var s = new Seat
            {
                Anchor = anchor,
                OnBoat = floor.Walk,
                Ignore = floor.Collider.transform,
                Item = floor.Walk ? null : floor.Collider.GetComponentInParent<PickupableItem>(),
                LocalSurface = anchor.InverseTransformPoint(floor.Point),
                LocalForward = anchor.InverseTransformDirection(facing),
                Floor = true,
                Pose = FloorPoses[Random.Range(0, FloorPoses.Length)],
                FloorBelow = 0f,
            };
            Sit(s, $"the floor ({Describe(floor)})");
        }

        private static readonly SeatPose[] FloorPoses =
            { SeatPose.FloorLegsOut, SeatPose.FloorCrossLegged, SeatPose.FloorKneeUp, SeatPose.FloorKneesHugged };

        /// <summary>Sitting on the floor, the sit key again: the next floor pose, round and round.</summary>
        private void NextFloorPose()
        {
            int i = System.Array.IndexOf(FloorPoses, _seat.Pose);
            _seat.Pose = FloorPoses[(i + 1) % FloorPoses.Length];
            Plugin.Log.LogInfo("[Seating] floor pose: " + PoseName(_seat.Pose));
        }

        private static string PoseName(SeatPose pose)
        {
            switch (pose)
            {
                case SeatPose.Straddle: return "straddling";
                case SeatPose.Dangle: return "legs dangling";
                case SeatPose.FloorLegsOut: return "legs out";
                case SeatPose.FloorCrossLegged: return "cross-legged";
                case SeatPose.FloorKneeUp: return "one knee up";
                case SeatPose.FloorKneesHugged: return "knees hugged";
                default: return "feet down";
            }
        }

        /// <summary>For a sit key press that found nothing: every collider the ray passed and why it did not count.</summary>
        private static void LogWhatTheRayPassed(Vector3 origin, Vector3 dir, float distance)
        {
            var sb = new System.Text.StringBuilder("[Seating] nothing to sit on;");
            int total = 0;
            total += DescribePassed(sb, "visible", origin, dir, distance, false);
            Transform v, w;
            if (WalkFrames(out v, out w))
                total += DescribePassed(sb, "walking copy", ToWalk(origin, v, w), ToWalkDir(dir, v, w), distance, true);
            else
                sb.Append(" (not aboard a boat, one frame only)");
            if (total == 0) sb.Append(" the ray hit no collider at all");
            Plugin.Log.LogInfo(sb.ToString());
        }

        private static int DescribePassed(System.Text.StringBuilder sb, string frame, Vector3 origin, Vector3 dir, float distance, bool walk)
        {
            var all = Physics.RaycastAll(origin, dir, distance, ~0, QueryTriggerInteraction.Collide);
            if (all.Length == 0) return 0;
            System.Array.Sort(all, (x, y) => x.distance.CompareTo(y.distance));
            sb.Append($" {frame}:");
            foreach (var h in all)
            {
                var c = h.collider;
                string why = c.gameObject.layer == 2 && !IsStaticScenery(c) ? "Ignore Raycast layer, not solid scenery"
                    : (Physics.DefaultRaycastLayers & (1 << c.gameObject.layer)) == 0 ? "layer not raycast"
                    : Skip(c, walk) ? (c.isTrigger ? "trigger that is not an item" : walk ? "not part of the boat, or the player" : "rough shape on a rigidbody, or the player")
                    : "counted";
                sb.Append($" [{h.distance:F2} m '{Path(c.transform)}' {c.GetType().Name} layer {c.gameObject.layer}{(c.isTrigger ? " trigger" : "")}: {why}]");
            }
            return all.Length;
        }

        /// <summary>
        /// On a rail or a narrow ledge, swing the legs over to the other side. Standing up still returns the
        /// player to the side they sat down from, so this can never put them overboard.
        /// </summary>
        /// <summary>
        /// Swing the legs over to the far side of a ledge. <paramref name="pressed"/> is the sit key's own swing, which says
        /// why it could not and turns the view with the body. False if there is no far side to swing to.
        /// </summary>
        private bool TrySwingLegs(bool pressed = true)
        {
            var s = _seat;
            Vector3 surface = s.Anchor.TransformPoint(s.LocalSurface);
            Vector3 forward = Flat(s.Anchor.TransformDirection(s.LocalForward));
            Vector3 back = -forward;

            Vector3 far;
            if (!FindEdge(surface, back, 0.6f, out far))
            {
                if (pressed) Hint("Too wide to swing your legs over.");
                return false;
            }
            Vector3 near = s.Anchor.TransformPoint(s.LocalEdge);
            float width = Vector3.Distance(Flat3(near), Flat3(far));
            Vector3 newSurface = width < 2f * HipSetback + 0.06f
                ? new Vector3((near.x + far.x) * 0.5f, surface.y, (near.z + far.z) * 0.5f)
                : SeatBack(far, back, surface.y);
            if (!HasHeadroom(newSurface, s.Ignore))
            {
                if (pressed) Hint("No room to swing your legs over.");
                return false;
            }

            Hit floor;
            float below = RaycastDown(far + back * 0.30f + Vector3.up * 0.02f, 6f, s.Ignore, out floor) ? surface.y - floor.Point.y : 99f;

            Reface(forward, back, pressed);
            s.LocalSurface = s.Anchor.InverseTransformPoint(newSurface);
            s.LocalForward = s.Anchor.InverseTransformDirection(back);
            s.LocalEdge = s.Anchor.InverseTransformPoint(far);
            s.Pose = below > LegReach ? SeatPose.Dangle : SeatPose.FeetDown;
            s.FloorBelow = Mathf.Min(below, 6f);
            Plugin.Log.LogInfo($"[Seating] swung legs over, {(s.Pose == SeatPose.Dangle ? "dangling" : "feet down")} ({below:F2} m to the floor)");
            return true;
        }

        /// <summary>
        /// The seat now faces another way: ease the eye over to the new seat point, and unless <paramref name="turnView"/>
        /// is false ease the view round by the same turn, on top of wherever the player is looking. A half turn goes back
        /// the way the last one came.
        /// </summary>
        private void Reface(Vector3 from, Vector3 to, bool turnView = true)
        {
            float turn = Vector3.SignedAngle(from, to, Vector3.up);
            if (Mathf.Abs(turn) > 150f)
            {
                float round = Mathf.Repeat(turn, 360f);
                turn = _swingSign > 0f ? round : round - 360f;
                _swingSign = -_swingSign;
            }
            if (turnView) _turnGoal += turn;
            ForgetTable();   // the table was found from the old facing; look again from the new one
            Transform observer = Refs.observerMirror.transform;
            _startEyeLocal = _seat.Anchor.InverseTransformPoint(EyeWorld(observer));
            _sitTime = Time.time;
            _settleYaw = false;
        }

        private void Sit(Seat s, string what)
        {
            BoatRefs aboard = BoatAboard();
            BoatRefs seatBoat = BoatOf(s);
            if (seatBoat != aboard)
            {
                Hint(aboard != null && seatBoat == null ? "Step ashore to sit there." : "Step aboard to sit there.");
                return;
            }

            Transform observer = Refs.observerMirror.transform;
            _seat = s;
            ForgetTable();
            _sitTime = Time.time;
            TakeSeatEye(observer);
            _startEyeLocal = s.Anchor.InverseTransformPoint(EyeWorld(observer));
            _startYaw = observer.localEulerAngles.y;
            _targetYaw = YawInParent(observer, Flat(s.Anchor.TransformDirection(s.LocalForward)));
            _settleYaw = true;
            _turnGoal = _turnDone = _turnVel = 0f;
            _swingSign = 1f;

            _heldElsewhere = 0;
            _watchStranded = false;
            SetControls(false);
            Refs.observerMirror.enabled = false;
            _controlTaken = true;
            Transform controller = Refs.charController.transform;
            _frozenParent = controller.parent;
            _frozenLocal = controller.localPosition;
            _frozenFromAnchor = controller.position - s.Anchor.position;
            s.AboardBoat = GameState.currentBoat;
            ClearCrouch();
            Plugin.Log.LogInfo($"[Seating] sat on {what}: {PoseName(s.Pose)} ({s.FloorBelow:F2} m to the floor)");
        }

        // ---- standing up -------------------------------------------------------------------------------

        /// <summary>Stand up at once, handing the controls straight back, for something that needs the player on their feet.</summary>
        internal void StandUpNow(string why)
        {
            if (_seat == null && !_rising) return;
            Plugin.Log.LogInfo("[Seating] stood up: " + why);
            StandUp(false);
        }

        private void StandUp(bool smooth)
        {
            _seat = null;
            _holdingFromSeat = false;
            ClearSeatedControl();
            _turnGoal = _turnDone = _turnVel = 0f;
            if (!smooth || !FramesMatch()) { FinishStand(); return; }
            _rising = true;
            _riseTime = Time.time;
            _riseFrom = Refs.observerMirror.transform.localPosition;
        }

        /// <summary>Ease the view back up to the standing player before handing control back.</summary>
        private void Rise()
        {
            // A bed pins the observer (Sleep.Update) and recovery writes it. Nothing pins it in a sleep outside a bed, so
            // the rise finishes under the fade.
            if (GameState.inBed != null || GameState.recovering || !FramesMatch()) { FinishStand(); return; }
            float t = Smooth01((Time.time - _riseTime) / RiseSeconds);
            Refs.observerMirror.transform.localPosition = Vector3.Lerp(_riseFrom, Refs.charController.transform.localPosition, t);
            if (t >= 1f) FinishStand();
        }

        private void FinishStand()
        {
            _rising = false;
            _holdingFromSeat = false;
            ClearSeatedControl();
            if (!_controlTaken) return;
            string keep = null;
            try { keep = KeepControlsReason(); }
            catch (System.Exception e) { Plugin.Log.LogError("[Seating] " + e); }   // fail open: hand the controls back
            _controlTaken = false;
            _heldElsewhere = 0;
            // In bed, Sleep.LeaveBed turns the mirror back on. Turning it on here drags the view to the pre-sit spot.
            if (Refs.observerMirror != null && GameState.inBed == null) Refs.observerMirror.enabled = true;
            if (keep != null)
            {
                Plugin.Log.LogInfo("[Seating] stood up without the controls: " + keep);
                _watchStranded = true;
                _strandedFor = 0f;
                if (Refs.charController != null)
                {
                    _strandedParent = Refs.charController.transform.parent;
                    _strandedLocal = Refs.charController.transform.localPosition;
                }
                return;
            }
            if (Refs.charController != null && Refs.ovrController != null) SetControls(true);
        }

        /// <summary>
        /// The observer mirror copies the controller's local position onto the observer, which only means the
        /// same place when both hang off matching parents (the boat and its walking copy, or the shifting world).
        /// </summary>
        private static bool FramesMatch()
        {
            var o = Refs.observerMirror.transform.parent;
            var c = Refs.charController.transform.parent;
            return o != null && c != null && (o == c || o.name == c.name || GameState.currentBoat != null);
        }

        // ---- sharing the controls ----------------------------------------------------------------------

        /// <summary>
        /// Every Refs.SetPlayerControl call, through SeatKeepsControlsPatch. While the seat holds the controls, other code's
        /// turn-offs are counted and its hand-backs are skipped (false), so closing a chart or letting go of a control
        /// leaves the player seated.
        /// </summary>
        internal bool AllowSetPlayerControl(bool state)
        {
            if (_ownCall) return true;
            // Stands aside when not seated, and when Update has stopped running, so a stuck seat never swallows the game's hand-backs.
            if (!_controlTaken || Time.frameCount - _tickFrame > 2)
            {
                if (state) _watchStranded = false;   // whoever held the controls after standing up handed them back
                return true;
            }
            if (!state) { _heldElsewhere++; return true; }
            if (_heldElsewhere > 0)
            {
                _heldElsewhere--;
                // The last holder is done, and so is whatever it did to the view (Three Sheets stands the camera back up
                // just after handing the controls back).
                if (_heldElsewhere == 0) RetakeSeatEyeNextFrame();
            }
            Plugin.Log.LogInfo("[Seating] kept the controls: handed back while sitting");
            return false;
        }

        /// <summary>True while the seat holds the controls and something that turned them off during the seat has not handed them back.</summary>
        internal static bool ControlsHeldElsewhere { get { return Instance != null && Instance._controlTaken && Instance._heldElsewhere > 0; } }

        private void SetControls(bool on)
        {
            _ownCall = true;
            try { Refs.SetPlayerControl(on); }
            finally { _ownCall = false; }
        }

        /// <summary>Whether something moved the switched-off controller since sitting down (a ladder, the ratlines, a teleport).</summary>
        private bool ControllerMoved(Seat s)
        {
            Transform c = Refs.charController.transform;
            if (c.parent != _frozenParent) return true;
            float limit = MovedMeters * MovedMeters;
            // Aboard, the switched-off controller hangs off the walking copy, and only deliberate movers write it (the
            // ratlines, the Shipyard Expansion ladder, co-op placement).
            if (s.AboardBoat != null) return (c.localPosition - _frozenLocal).sqrMagnitude > limit;
            // Ashore it hangs off the shifting world, whose children the floating origin moves one by one, so it is measured
            // from the seat, which moves with it. This catches the game's boat ladders and the Realistic Skies observatory ladder.
            // A seat on an item is left out: the controller cannot move ashore, so a chair or crate settling, sliding or
            // being nudged is all this would measure. Pin's own distance guards still catch a real teleport.
            if (s.Item != null) return false;
            return (c.position - s.Anchor.position - _frozenFromAnchor).sqrMagnitude > limit;
        }

        /// <summary>Why standing up leaves the controls off for their other holder to hand back, or null to hand them back now.</summary>
        private string KeepControlsReason()
        {
            if (GameState.inBed != null) return "in bed";
            if (GameState.sleeping) return "asleep";
            if (GameState.recovering) return "recovering";
            if (LocalInteraction.StickyControl(LocalInteraction.Pointer) != null) return "holding a control";
            if (_heldElsewhere > 0) return "something else has them";
            return null;
        }

        /// <summary>
        /// After standing up without the controls: once nothing that could still be holding them is in sight for a while,
        /// nothing is moving the player, and nothing has handed them back, hand them back. Every known holder pairs its
        /// turn-off with a hand-back, so this only catches one that never does.
        /// </summary>
        private void WatchStranded()
        {
            if (!_watchStranded) return;
            try
            {
                if (Refs.charController.enabled) { _watchStranded = false; return; }
                // Something moving the switched-off controller holds the controls while it does: a Shipyard Expansion ladder
                // at its slowest climb speed takes longer than the timeout to reach a masthead. A floating-origin shift
                // ashore also counts once, which only restarts the wait.
                Transform c = Refs.charController.transform;
                if (c.parent != _strandedParent || (c.localPosition - _strandedLocal).sqrMagnitude > 1e-6f)
                {
                    _strandedParent = c.parent;
                    _strandedLocal = c.localPosition;
                    _strandedFor = 0f;
                    return;
                }
                if (ControlsVisiblyHeld()) { _strandedFor = 0f; return; }
                _strandedFor += Time.unscaledDeltaTime;
                if (_strandedFor < StrandedSeconds) return;
                Plugin.Log.LogInfo($"[Seating] gave the controls back: nothing handed them back {StrandedSeconds:F0} s after standing up");
            }
            catch (System.Exception e) { Plugin.Log.LogError("[Seating] " + e); }   // fail open: hand the controls back
            _watchStranded = false;
            if (Refs.charController != null && Refs.ovrController != null) SetControls(true);
        }

        /// <summary>Something that holds the controls for as long as it shows: a menu, a bed, sleep, recovery, loading, a held control.</summary>
        private static bool ControlsVisiblyHeld()
        {
            return !GameState.playing || GameState.currentlyLoading || GameState.inCursorMenu || GameState.inBed != null
                || GameState.sleeping || GameState.recovering || GameState.currentShipyard != null
                // The co-op join blackout and Three Sheets' blackout turn mouse look off along with the controls.
                || !MouseLook.MouseLookIsEnabled()
                || Downed.HoldsView
                || LocalInteraction.StickyControl(LocalInteraction.Pointer) != null;
        }

        // ---- checks ------------------------------------------------------------------------------------

        private static string CannotSitReason()
        {
            if (GameState.inBed || GameState.sleeping || GameState.recovering || GameState.currentlyLoading) return "";
            if (GameState.currentShipyard != null || GameState.inCursorMenu) return "";
            // Both third person views take the eye camera away to the orbit rig, so the ray the sit key casts would
            // start behind the player. Refused, but said out loud rather than swallowed.
            if (BoatCamera.on) return "Switch to first person to sit down.";
            if (PlayerSwimming.swimming) return "Can't sit while swimming.";
            Transform control;
            bool holding = LocalInteraction.StickyControl(LocalInteraction.Pointer) != null || PlayerModel.GetLocalControl(out control) != InteractionKind.None;
            // Logged only: an empty reason puts nothing on screen.
            if (holding) { Plugin.Log.LogInfo("[Seating] refused: holding a control, let go of it first"); return ""; }
            if (!Refs.charController.enabled) return "";
            var pointer = LocalInteraction.Pointer;
            var held = pointer != null ? pointer.GetHeldItem() : null;
            if (held != null && held.big) return "Put it down first.";
            return null;
        }

        // ShipItem has its own `name` field, the shop display name ("chair"), which hides the GameObject's name
        // ("75 chair M large 1(Clone)"), so both are read through the GameObject where the model matters.
        internal static bool IsChair(ShipItem item)
        {
            return item != null && (item.name.IndexOf("chair", System.StringComparison.OrdinalIgnoreCase) >= 0
                || item.gameObject.name.IndexOf("chair", System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>The game's large M chairs have a backrest on their local -Y side (measured from the meshes).</summary>
        private static bool HasBackrest(ShipItem chair)
        {
            return chair.gameObject.name.IndexOf("chair M large", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Vector3 ChairFacing(ShipItem chair, Vector3 seat, Vector3 feet)
        {
            if (HasBackrest(chair)) return Flat(chair.transform.TransformDirection(Vector3.up));
            Vector3 toward = Flat(feet - seat);
            return toward.sqrMagnitude > 1e-4f ? toward : Flat(chair.transform.TransformDirection(Vector3.up));
        }

        /// <summary>Walk from a point on a surface toward a direction until the surface drops away.</summary>
        private static bool FindEdge(Vector3 top, Vector3 dir, float maxDistance, out Vector3 edge)
        {
            edge = top;
            for (float d = 0.04f; d <= maxDistance; d += 0.04f)
            {
                Vector3 p = top + dir * d;
                Hit h;
                if (!RaycastDown(p + Vector3.up * 0.25f, 0.34f, null, out h) || Mathf.Abs(h.Point.y - top.y) > 0.06f || h.Normal.y < LevelNormal - 0.05f)
                {
                    edge = top + dir * (d - 0.04f);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The direction straight out from an edge, on the side of <paramref name="toward"/>: the edge is found
        /// 20 cm to either side of <paramref name="top"/>, and the facing is perpendicular to the line through
        /// both. False when either side is off the surface (a post rather than a rail) or the edge curves too much.
        /// A rail that climbs toward the bow is followed: each side is measured from its own height.
        /// </summary>
        private static bool SquareToEdge(Vector3 top, Vector3 toward, out Vector3 square)
        {
            square = toward;
            Vector3 side = Vector3.Cross(Vector3.up, toward).normalized;
            Hit ha, hb;
            if (!RaycastDown(top + side * 0.2f + Vector3.up * 0.25f, 0.5f, null, out ha) || Mathf.Abs(ha.Point.y - top.y) > 0.12f) return false;
            if (!RaycastDown(top - side * 0.2f + Vector3.up * 0.25f, 0.5f, null, out hb) || Mathf.Abs(hb.Point.y - top.y) > 0.12f) return false;
            Vector3 a, b;
            if (!FindEdge(ha.Point, toward, 0.9f, out a) || !FindEdge(hb.Point, toward, 0.9f, out b)) return false;
            Vector3 along = Flat(a - b);
            if (along.sqrMagnitude < 1e-4f) return false;
            Vector3 n = Vector3.Cross(along, Vector3.up).normalized;
            if (Vector3.Dot(n, toward) < 0f) n = -n;
            if (Vector3.Angle(n, toward) > 60f) return false;
            square = n;
            return true;
        }

        /// <summary>The hips go a little in from the edge, if the surface is there; otherwise right at the edge.</summary>
        private static Vector3 SeatBack(Vector3 edge, Vector3 toward, float topY)
        {
            Vector3 p = edge - toward * HipSetback;
            Hit h;
            if (RaycastDown(p + Vector3.up * 0.25f, 0.34f, null, out h) && Mathf.Abs(h.Point.y - topY) < 0.06f) return h.Point;
            return new Vector3(edge.x, topY, edge.z);
        }

        /// <summary>
        /// Room for the hips along the edge: the surface carries on 14 cm to either side, level with the seat, or
        /// climbing steadily through it, the way a gunwale rises toward the bow.
        /// </summary>
        private static bool HasWidth(Vector3 surface, Vector3 toward, float topY)
        {
            Vector3 side = Vector3.Cross(Vector3.up, toward).normalized;
            Hit a, b;
            if (!RaycastDown(surface + side * 0.14f + Vector3.up * 0.25f, 0.5f, null, out a)) return false;
            if (!RaycastDown(surface - side * 0.14f + Vector3.up * 0.25f, 0.5f, null, out b)) return false;
            float da = a.Point.y - topY, db = b.Point.y - topY;
            if (Mathf.Abs(da) < 0.08f && Mathf.Abs(db) < 0.08f) return true;
            return Mathf.Abs(da + db) < 0.05f && Mathf.Abs(da) < 0.16f;
        }

        /// <summary>
        /// A bowsprit, a crosstree, a yard: narrow across its top, long along it, with nothing under either side
        /// for a good way down. Measured by walking the surface out from <paramref name="top"/> in eight directions.
        /// </summary>
        private static bool FindSpar(Vector3 top, out SparShape spar)
        {
            spar = default(SparShape);
            float narrowest = float.MaxValue;
            Vector3 across = Vector3.zero;
            Vector3 end;
            for (int i = 0; i < 8; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                float w = Reach(top, d, 0.4f, out end) + Reach(top, -d, 0.4f, out end);
                if (w < narrowest) { narrowest = w; across = d; }
            }
            if (narrowest > SparMaxWidth) return false;

            Vector3 a, b;
            Reach(top, across, 0.4f, out a);
            Reach(top, -across, 0.4f, out b);
            Vector3 mid = (a + b) * 0.5f;
            Hit crown;
            if (!RaycastDown(new Vector3(mid.x, Mathf.Max(top.y, Mathf.Max(a.y, b.y)) + 0.2f, mid.z), 0.5f, null, out crown)) return false;

            Vector3 axis = Vector3.Cross(Vector3.up, across).normalized;
            float length = Reach(crown.Point, axis, 0.6f, out end) + Reach(crown.Point, -axis, 0.6f, out end);
            if (length < SparMinLength) return false;

            for (int side = -1; side <= 1; side += 2)
            {
                Hit below;
                Vector3 beside = crown.Point + across * (side * (narrowest * 0.5f + 0.14f));
                if (RaycastDown(beside + Vector3.up * 0.05f, SparOpenBelow, null, out below)) return false;
            }
            spar = new SparShape { Center = crown.Point, Axis = axis, Across = across, Width = narrowest };
            return true;
        }

        /// <summary>
        /// How far a surface carries on from <paramref name="start"/> (a point on it) in a level direction, over
        /// slopes up to about 50 degrees: across a round spar that is most of the way to its sides, and along a
        /// bowsprit it follows the climb.
        /// </summary>
        private static float Reach(Vector3 start, Vector3 dir, float max, out Vector3 end)
        {
            const float step = 0.03f;
            end = start;
            float d = 0f;
            while (d + step <= max + 1e-4f)
            {
                Hit h;
                if (!RaycastDown(end + dir * step + Vector3.up * 0.1f, 0.2f, null, out h) || Mathf.Abs(h.Point.y - end.y) > step * 1.2f) break;
                end = h.Point;
                d += step;
            }
            return d;
        }

        /// <summary>Room for a sitting torso above the seat, in both copies of the boat.</summary>
        /// <param name="snug">A chair pulled up to a table: a slimmer torso starting higher, so the table edge a hand's
        /// width in front of the hips does not count as in the way.</param>
        private static bool HasHeadroom(Vector3 surface, Transform ignore, bool snug = false)
        {
            float radius = snug ? 0.11f : 0.16f;
            Vector3 p0 = surface + Vector3.up * (snug ? 0.45f : 0.35f), p1 = surface + Vector3.up * 0.95f;
            // Solid colliders only. Items' own colliders are triggers (see Skip), and counting those here blocked
            // every seat: something item-owned is always in that space.
            if (Blocked(Physics.OverlapCapsule(p0, p1, radius, SeatLayers, QueryTriggerInteraction.Ignore), false, ignore, "visible")) return false;
            Transform v, w;
            if (WalkFrames(out v, out w)
                && Blocked(Physics.OverlapCapsule(ToWalk(p0, v, w), ToWalk(p1, v, w), radius, SeatLayers, QueryTriggerInteraction.Ignore), true, ignore, "walking copy"))
                return false;
            return true;
        }

        private static bool Blocked(Collider[] cols, bool walk, Transform ignore, string frame)
        {
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (Skip(c, walk) || (ignore != null && c.transform.IsChildOf(ignore))) continue;
                Plugin.Log.LogInfo($"[Seating] no room: '{Path(c.transform)}' ({c.GetType().Name}, layer {c.gameObject.layer}, {frame}) is in the way");
                return true;
            }
            return false;
        }

        // ---- raycasts ----------------------------------------------------------------------------------

        private static readonly RaycastHit[] _hits = new RaycastHit[32];

        /// <summary>
        /// Nearest hit that is not the player, a held item or a trigger, in the visible frame and, aboard a boat,
        /// on its walking copy. A walking copy hit is reported where it sits on the visible boat.
        /// </summary>
        /// <param name="reject">Optional: hits to pass over, given the collider and the hit point in the visible frame.</param>
        private static bool Raycast(Vector3 origin, Vector3 dir, float distance, Transform ignore, out Hit best,
            System.Func<Collider, Vector3, bool> reject = null)
        {
            best = default(Hit);
            float bestD = float.MaxValue;
            CastOne(origin, dir, distance, ignore, false, null, null, ref best, ref bestD, 0f, reject);
            Transform v, w;
            // The visible frame wins a tie: its hull copy and the walking hull are the same mesh.
            if (WalkFrames(out v, out w))
                CastOne(ToWalk(origin, v, w), ToWalkDir(dir, v, w), distance, ignore, true, v, w, ref best, ref bestD, 0.02f, reject);
            return bestD < float.MaxValue;
        }

        private static void CastOne(Vector3 origin, Vector3 dir, float distance, Transform ignore, bool walk, Transform v, Transform w,
            ref Hit best, ref float bestD, float mustBeCloserBy = 0f, System.Func<Collider, Vector3, bool> reject = null)
        {
            int n = Physics.RaycastNonAlloc(origin, dir, _hits, distance, SeatLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var c = _hits[i].collider;
                if (c == null || Skip(c, walk)) continue;
                if (ignore != null && c.transform.IsChildOf(ignore)) continue;
                if (_hits[i].distance >= bestD - mustBeCloserBy) continue;
                Vector3 point = walk ? v.TransformPoint(w.InverseTransformPoint(_hits[i].point)) : _hits[i].point;
                if (reject != null && reject(c, point)) continue;
                bestD = _hits[i].distance;
                best = new Hit
                {
                    Point = point,
                    Normal = walk ? v.TransformDirection(w.InverseTransformDirection(_hits[i].normal)) : _hits[i].normal,
                    Distance = _hits[i].distance,
                    Collider = c,
                    Walk = walk,
                };
            }
        }

        private static bool RaycastDown(Vector3 origin, float distance, Transform ignore, out Hit hit)
        {
            return Raycast(origin, Vector3.down, distance, ignore, out hit);
        }

        private static bool RaycastOwnColliders(Transform item, Vector3 origin, float distance, out RaycastHit best)
        {
            best = default(RaycastHit);
            bool any = false;
            var ray = new Ray(origin, Vector3.down);
            // Triggers included: a placed item's own collider is a trigger (see Skip).
            foreach (var c in item.GetComponentsInChildren<Collider>())
            {
                RaycastHit h;
                if (!c.enabled || c.gameObject.layer == 2 || !c.Raycast(ray, out h, distance)) continue;
                if (!any || h.point.y > best.point.y) { best = h; any = true; }
            }
            return any;
        }

        /// <summary>
        /// The visible boat and its walking copy, when the player is aboard one. Both null-free and different, or
        /// false: on land the player and the view share one frame.
        /// </summary>
        private static bool WalkFrames(out Transform visual, out Transform walk)
        {
            visual = Refs.observerMirror != null ? Refs.observerMirror.transform.parent : null;
            walk = Refs.charController != null ? Refs.charController.transform.parent : null;
            return visual != null && walk != null && visual != walk && GameState.currentBoat != null;
        }

        private static Vector3 ToWalk(Vector3 p, Transform v, Transform w) { return w.TransformPoint(v.InverseTransformPoint(p)); }
        private static Vector3 ToWalkDir(Vector3 d, Transform v, Transform w) { return w.TransformDirection(v.InverseTransformDirection(d)); }

        /// <summary>What a seat found by this hit is kept relative to: the boat itself for its walking copy.</summary>
        private static Transform AnchorFor(Hit h)
        {
            if (h.Walk && Refs.observerMirror.transform.parent != null) return Refs.observerMirror.transform.parent;
            return h.Collider.transform;
        }

        /// <summary>
        /// The boat a seat is part of, by the object carrying BoatRefs, or null for anything ashore. The game disembarks a
        /// player whose view touches what is not part of their boat, and a seated view sits low enough to touch the seat,
        /// so a seat has to be on the same side of the boat's edge as the player. Items aboard hang off the boat, so they
        /// count as part of it.
        /// </summary>
        private static BoatRefs BoatOf(Seat s)
        {
            Transform t = s.OnBoat ? s.Anchor : (s.Ignore != null ? s.Ignore : s.Anchor);
            if (t == null) return null;
            // The hull copy the view collides with (layer 12) is made at the scene root; its owner is the hull.
            var hull = t.GetComponent<CleanableObjectCollider>();
            if (hull != null && hull.parentCleanable != null) t = hull.parentCleanable.transform;
            return t.GetComponentInParent<BoatRefs>();
        }

        /// <summary>The boat the player is aboard, from the visible player's parent, which boarding sets together with GameState.currentBoat.</summary>
        private static BoatRefs BoatAboard()
        {
            Transform p = Refs.observerMirror.transform.parent;
            return p != null ? p.GetComponentInParent<BoatRefs>() : null;
        }

        private void ForgetTable()
        {
            _tableFrame = null;
            _tableItem = null;
            _nextTableProbe = 0f;
        }

        /// <summary>Look for a table again twice a second, and drop one that was picked up or went away.</summary>
        private void WatchTable()
        {
            if (_tableFrame != null && (!_tableFrame.gameObject.activeInHierarchy || (_tableItem != null && _tableItem.held != null)))
                _tableFrame = null;
            if (Time.unscaledTime < _nextTableProbe) return;
            _nextTableProbe = Time.unscaledTime + TableProbeSeconds;
            if (_seat.Pose != SeatPose.FeetDown || SeatingTuning.ArmsOnTables == null || !SeatingTuning.ArmsOnTables.Value)
            {
                _tableFrame = null;
                return;
            }
            try { ProbeTable(); }
            catch (System.Exception e)
            {
                _tableFrame = null;
                Plugin.Log.LogWarning("[Seating] looking for a table failed: " + e.Message);
            }
        }

        /// <summary>
        /// A level top in front of the seat, between TableMinAboveSeat and TableMaxAboveSeat above it: a 2 by 6 grid of
        /// rays straight down ahead of the hips, in both copies of a boat. The height most of them agree on wins, so a
        /// mug or a lantern on the table does not, and at least three must agree. Its near edge is then walked back to
        /// in 2 cm steps.
        /// </summary>
        private void ProbeTable()
        {
            Vector3 hips, fwd; SeatPose pose; float floorY;
            if (!TryGetSeat(out hips, out fwd, out pose, out floorY)) { _tableFrame = null; return; }
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            float seatY = hips.y - HipAboveSurface;
            Transform ignore = _seat.Ignore != null ? _seat.Ignore : (_seat.Item != null ? _seat.Item.transform : null);

            const int Rows = 6;
            var heights = new float[Rows * 2];
            var hits = new Hit[Rows * 2];
            var have = new bool[Rows * 2];
            for (int r = 0; r < Rows; r++)
                for (int side = 0; side < 2; side++)
                {
                    int k = r * 2 + side;
                    Vector3 origin = hips + fwd * (0.25f + 0.1f * r) + right * (side == 0 ? -0.18f : 0.18f);
                    origin.y = seatY + TableMaxAboveSeat + 0.3f;
                    Hit h;
                    if (!RaycastDown(origin, 0.3f + TableMaxAboveSeat - TableMinAboveSeat + 0.05f, ignore, out h)) continue;
                    float above = h.Point.y - seatY;
                    if (h.Normal.y < 0.9f || above < TableMinAboveSeat || above > TableMaxAboveSeat) continue;
                    heights[k] = above; hits[k] = h; have[k] = true;
                }

            // The height the most hits share, within 3 cm.
            int bestCount = 0; float bestHeight = 0f;
            for (int i = 0; i < heights.Length; i++)
            {
                if (!have[i]) continue;
                int n = 0;
                for (int j = 0; j < heights.Length; j++)
                    if (have[j] && Mathf.Abs(heights[j] - heights[i]) <= 0.03f) n++;
                if (n > bestCount) { bestCount = n; bestHeight = heights[i]; }
            }
            if (bestCount < 3) { _tableFrame = null; _tableItem = null; return; }

            // The nearest row on that top, then back toward the seat until the top ends.
            int nearest = -1;
            for (int i = 0; i < heights.Length; i++)
                if (have[i] && Mathf.Abs(heights[i] - bestHeight) <= 0.03f && (nearest < 0 || i / 2 < nearest / 2)) nearest = i;
            float along = 0.25f + 0.1f * (nearest / 2);
            Hit top = hits[nearest];
            for (float d = along - 0.02f; d > 0.1f; d -= 0.02f)
            {
                Vector3 origin = hips + fwd * d;
                origin.y = seatY + bestHeight + 0.1f;
                Hit h;
                if (!RaycastDown(origin, 0.2f, ignore, out h) || Mathf.Abs(h.Point.y - seatY - bestHeight) > 0.03f) break;
                along = d;
            }

            Vector3 edge = hips + fwd * along;
            edge.y = seatY + bestHeight;
            // Hold it in the frame of what it is part of: the table itself when it can be seen here, else the visible
            // boat a walking copy hit was brought back to.
            Transform frame = top.Walk ? Refs.observerMirror.transform.parent : top.Collider.transform;
            if (frame == null) { _tableFrame = null; return; }
            bool wasNone = _tableFrame == null;
            _tableFrame = frame;
            _tableLocalEdge = frame.InverseTransformPoint(edge);
            _tableLocalUp = frame.InverseTransformDirection(top.Normal);
            _tableItem = top.Walk ? null : top.Collider.GetComponentInParent<PickupableItem>();
            if (wasNone)
                Plugin.Log.LogInfo($"[Seating] table in front: {Describe(top)}, {bestHeight:F2} m above the seat, edge {along:F2} m ahead");
        }

        private static string Describe(Hit h)
        {
            var c = h.Collider;
            return $"'{c.name}' ({c.GetType().Name}, layer {c.gameObject.layer}{(c.isTrigger ? ", trigger" : "")}, {(h.Walk ? "walking copy" : "visible")})";
        }

        /// <summary>
        /// Colliders that are not something to sit on or bump into.
        ///
        /// Visible frame: triggers are skipped (boarding zones, water, areas) EXCEPT an item's own: the game turns a
        /// placed item's collider into a trigger and lets an invisible copy on Ignore Raycast do the physics
        /// (ShipItem.CreateRigidbody), so without this a chair, crate or barrel could never be found.
        ///
        /// Walking copy: only the boat's own solid colliders. Whatever else happens to share that stretch of the
        /// world is not part of the boat.
        /// </summary>
        private static bool Skip(Collider c, bool walk)
        {
            if (c.gameObject.layer == 2 && !IsStaticScenery(c)) return true;
            if (Refs.charController != null && c.transform.IsChildOf(Refs.charController.transform)) return true;
            if (Refs.observerMirror != null && c.transform.IsChildOf(Refs.observerMirror.transform)) return true;
            if (walk)
            {
                Transform w = Refs.charController != null ? Refs.charController.transform.parent : null;
                return c.isTrigger || w == null || !c.transform.IsChildOf(w);
            }
            var item = c.GetComponentInParent<PickupableItem>();
            // Only a shop item's own trigger (a chair, a crate, a stove). Mooring ropes are pickupable too, and their
            // click spheres float over the water.
            if (c.isTrigger && (!(item is ShipItem) || item.held != null)) return true;
            // A shape sitting right on a boat's rigidbody (the hull capsule, the convex hull) is a rough envelope
            // around the whole ship, not its rails or deck: sitting on one floats the player inside a balcony.
            if (item == null && c.attachedRigidbody != null && c.attachedRigidbody.transform == c.transform)
            {
                var mesh = c as MeshCollider;
                if (mesh == null || mesh.convex) return true;
            }
            return false;
        }

        /// <summary>
        /// Layers the seat probes look at: everything a ray normally hits, plus Ignore Raycast. The game puts its
        /// docks there (island scenery 'dock' boxes, so its pointer looks straight through them), next to held items,
        /// items' physics copies and boats' rough hull shapes, which <see cref="IsStaticScenery"/> tells apart.
        /// </summary>
        internal static readonly int SeatLayers = Physics.DefaultRaycastLayers | (1 << 2);

        /// <summary>
        /// An Ignore Raycast collider that is solid ground to sit on: not a trigger, on no rigidbody (items' physics
        /// copies and boats have one), and not part of an item.
        /// </summary>
        internal static bool IsStaticScenery(Collider c)
        {
            return !c.isTrigger && c.attachedRigidbody == null && c.GetComponentInParent<PickupableItem>() == null;
        }

        // ---- helpers -----------------------------------------------------------------------------------

        private static Vector3 _eyeLocal = new Vector3(0f, 0.75f, 0f);

        // Seated, the eye camera's local position on its mount, as the seat keeps it (see TakeSeatEye).
        private static Vector3 _seatEyeOnMount;
        private static bool _retakeSeatEye;       // take it again: whatever else held the controls during the seat handed them back
        private static int _retakeSeatEyeFrame;   // the frame that asked, so the holder has had its LateUpdate to put the view back
        private static bool _eyeAway;             // the orbit camera had the eye camera the last time it was looked for
        // Seated, the eye camera this far from its place on the mount means something else is moving the view.
        private const float EyeDisplacedMeters = 0.1f;

        /// <summary>
        /// Where the first-person eye is on the body, world space. Read live while the eye camera hangs off the
        /// observer; while the orbit camera has taken it away, the last offset measured in first person stands in.
        ///
        /// Read from the camera's mount (TrackingSpace), where the game keeps the camera at local zero, not from the
        /// camera itself. Crouching and head bob move the rig above the mount and a bed moves the mount, so those still
        /// count. An effect that places the camera does not: Three Sheets' blackout fall sets the camera's world position
        /// every frame, and pinning the observer to that camera moved the observer by the same step every frame.
        ///
        /// Seated, the camera's place on the mount as taken when the seat started is added, so a camera another mod left
        /// off its mount before sitting (Three Sheets' physical fall leaves it 0.3 m down) still sits at the seated eye.
        /// Not seated (a bed, knocked down), the mount alone.
        /// </summary>
        internal static Vector3 EyeWorld(Transform observer)
        {
            Transform eye, mount;
            if (EyeOnBody(observer, out eye, out mount))
                _eyeLocal = observer.InverseTransformPoint(IsSeated && mount != eye ? mount.TransformPoint(_seatEyeOnMount) : mount.position);
            return observer.TransformPoint(_eyeLocal);
        }

        /// <summary>
        /// The eye camera and the mount it hangs from, while the camera hangs off the observer; false while the orbit
        /// camera has it. The only way back is BoatCamera.SwitchOff, which puts the camera at local zero on the mount, so
        /// the seat's record of it goes to zero too. A camera found exactly at zero counts the same: ashore, with the
        /// follow camera off, the game switches the orbit camera on and straight back off within one frame, so nothing
        /// sees it away.
        /// </summary>
        private static bool EyeOnBody(Transform observer, out Transform eye, out Transform mount)
        {
            eye = EyeTransform();
            mount = null;
            if (eye == null) return false;
            if (!eye.IsChildOf(observer)) { _eyeAway = true; return false; }
            mount = eye.parent != null && eye.parent != observer ? eye.parent : eye;
            if (_eyeAway || eye.localPosition == Vector3.zero)
            {
                _eyeAway = false;
                _seatEyeOnMount = Vector3.zero;
            }
            return true;
        }

        /// <summary>
        /// Record the eye camera's local position on its mount for the seat to keep. Taken when the seat starts, and again
        /// a frame after whatever else took the controls during the seat hands them back, once it has put the view back.
        /// Never read every frame: a camera another mod places in world space would feed back into the pin again.
        /// </summary>
        private static void TakeSeatEye(Transform observer)
        {
            _retakeSeatEye = false;
            Transform eye, mount;
            _seatEyeOnMount = EyeOnBody(observer, out eye, out mount) && mount != eye ? eye.localPosition : Vector3.zero;
        }

        private static void RetakeSeatEyeNextFrame()
        {
            _retakeSeatEye = true;
            _retakeSeatEyeFrame = Time.frameCount;
        }

        /// <summary>
        /// True while seated in first person with the eye camera more than 10 cm from where the seat keeps it on its
        /// mount: something else is moving the view, such as a Three Sheets blackout fall or collapse, and would look back
        /// at the seated body from outside it. The game only moves the camera on its mount through the orbit camera, which
        /// takes it off the observer first (crouching and head bob move the rig above the mount, and sitting, turning,
        /// the boat and the world shifting move the observer), so this stays false in normal play.
        /// </summary>
        internal static bool EyeDisplaced
        {
            get
            {
                if (!IsSeated || Refs.observerMirror == null) return false;
                Transform eye, mount;
                if (!EyeOnBody(Refs.observerMirror.transform, out eye, out mount) || mount == eye) return false;
                return mount.TransformVector(eye.localPosition - _seatEyeOnMount).sqrMagnitude > EyeDisplacedMeters * EyeDisplacedMeters;
            }
        }

        private static Transform _eye;

        /// <summary>The first-person camera (CenterEyeAnchor), not whichever camera is main right now.</summary>
        private static Transform EyeTransform()
        {
            if (_eye != null) return _eye;
            if (Refs.ovrCameraRig == null) return null;
            foreach (var cam in Refs.ovrCameraRig.GetComponentsInChildren<Camera>(true))
                if (cam.CompareTag("MainCamera")) { _eye = cam.transform; break; }
            return _eye;
        }

        /// <summary>The player's soles in the visual frame the deck and seats render in.</summary>
        private static Vector3 Feet()
        {
            return Refs.observerMirror.transform.position - Vector3.up * VanillaPlayer.ControllerFeetGap();
        }

        private static float YawInParent(Transform t, Vector3 worldDir)
        {
            Vector3 d = t.parent != null ? t.parent.InverseTransformDirection(worldDir) : worldDir;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.zero;
        }

        private static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }

        private static string Path(Transform t)
        {
            string p = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>Show why sitting did not work, and log it with what was being looked at.</summary>
        private void Hint(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _hint = text;
            _hintUntil = Time.time + 2.2f;
            Plugin.Log.LogInfo("[Seating] refused: " + text + (_tryContext != null ? " (" + _tryContext + ")" : ""));
        }

        private string _tryContext;   // what the last sit attempt was looking at, for the log

        private void OnGUI()
        {
            if (!GameState.playing || GameState.inCursorMenu) return;
            bool seated = _seat != null && SeatingTuning.ShowSeatedLabel.Value && !BoatCamera.on && !GameState.sleeping;
            bool hint = _hint != null && Time.time < _hintUntil;
            if (!seated && !hint) return;

            // Sized like the Character screen (SailwindSkin.UiScale), with no fitting: it is one centered line.
            // The style is rebuilt only when the scale changes, which is a resize or the setting, not per frame.
            float s = SailwindSkin.UiScale;
            if (_labelStyle == null || s != _labelScale)
            {
                var stock = GUI.skin.label;
                _labelStyle = new GUIStyle(stock) { alignment = TextAnchor.MiddleCenter, fontSize = SailwindSkin.Px(18f, s) }.WithFont();
                _labelStyle.padding = new RectOffset(SailwindSkin.Px(stock.padding.left, s), SailwindSkin.Px(stock.padding.right, s),
                    SailwindSkin.Px(stock.padding.top, s), SailwindSkin.Px(stock.padding.bottom, s));
                _labelStyle.normal.textColor = Color.white;
                // Copied from the shared skin, which another mod can have changed: a label given a background there
                // would come through here.
                _labelStyle.normal.background = null;
                _labelStyle.hover.background = null;
                _labelStyle.active.background = null;
                _labelStyle.focused.background = null;
                _labelScale = s;
            }
            var old = GUI.color;
            float y = Screen.height - SailwindSkin.Px(64f, s), h = SailwindSkin.Px(28f, s);
            if (hint)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.8f);
                GUI.Label(CenteredLine(_hint, y, h, s), _hint, _labelStyle);
                y -= SailwindSkin.Px(26f, s);
            }
            if (seated)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.45f);
                GUI.Label(CenteredLine("(seated)", y, h, s), "(seated)", _labelStyle);
            }
            GUI.color = old;
        }

        // One line of text, centered and only as wide as it is.
        private Rect CenteredLine(string text, float y, float h, float s)
        {
            float w = Mathf.Min(Screen.width, _labelStyle.CalcSize(new GUIContent(text)).x + SailwindSkin.Px(8f, s));
            return new Rect((Screen.width - w) * 0.5f, y, w, h);
        }
    }

    /// <summary>Right-clicking a chair that is set down sits on it, the same gesture the game uses for its beds.</summary>
    // Empty argument list: the base class also has OnAltActivate(GoPointer), and an unqualified lookup can be
    // ambiguous, which would fail the whole PatchAll.
    [HarmonyPatch(typeof(ShipItem), "OnAltActivate", new System.Type[0])]
    internal static class ChairAltActivatePatch
    {
        private static void Postfix(ShipItem __instance)
        {
            if (__instance == null || !__instance.sold || __instance.held != null || !Seating.IsChair(__instance)) return;
            if (Seating.Instance != null) Seating.Instance.TrySitOnChair(__instance);
        }
    }

    /// <summary>
    /// While the local player sits, other code's hand-backs of the controls are kept by the seat and its turn-offs are
    /// counted (see Seating.AllowSetPlayerControl). Stands aside when not seated or when Seating has stopped updating.
    /// </summary>
    [HarmonyPatch(typeof(Refs), nameof(Refs.SetPlayerControl))]
    internal static class SeatKeepsControlsPatch
    {
        private static bool Prefix(bool state)
        {
            try { return Seating.Instance == null || Seating.Instance.AllowSetPlayerControl(state); }
            catch (System.Exception e) { Plugin.Log.LogError("[Seating] " + e); return true; }
        }
    }
}
