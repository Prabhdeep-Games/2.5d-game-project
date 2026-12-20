using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace TheSpaceBetween
{
    /// <summary>
    /// A placeholder security drone that hunts the protagonist through Sector Pursuit. It flies along a DroneRoute, so it
    /// never has to find a way around anything, and it is moved directly, with no collider and no physics.
    ///
    /// - Dormant, hidden in its hatch, until Reveal or Activate.
    /// - Revealing: comes down out of the hatch while the protagonist still has no control (the intercom), sweeping its
    ///   light, so the player sees who they will be running from. It never catches anyone while revealing.
    /// - Searching: drifts along the route sweeping its light, until the player is within Detect Range with a clear line
    ///   of sight (and at least Min Search Seconds have passed).
    /// - Pursuing: follows at Pursuit Speed, a little slower than the player's run and a little faster than the walk, so
    ///   running pulls away and walking or stopping lets it close in. More than Leash Gap behind it keeps up at Chase
    ///   Speed (just above the run) while in view, so it stays on screen behind the player, and catches up quickly only
    ///   while out of the camera's view, so it is never seen jumping forward.
    /// - Within Capture Gap of the player for Capture Seconds, it catches them: the player's room fails with the title
    ///   CONTAINED, and the drone goes back behind the room's start while the view is dark.
    /// - Past Climb From the player is on the walls of the shaft: the hunt goes on up the route in the same way, without
    ///   ever waiting, and touching the player is enough to catch them.
    /// - Holding and Exiting: the endpoint stops it, then sends it along the rest of the route at Exit Speed.
    /// - Patrol (a scene without a player, such as the main menu): it floats along its route back and forth, easing in
    ///   and out, drifting and leaning into its moves, and now and then stops to look at something that caught its eye
    ///   (a Patrol Interest: the camera, the protagonist, the other drone), tilting its head and turning its light on it.
    ///   It never hunts or catches anyone, and stays silent.
    /// - Scripted: a scene such as the search in Containment Breach moves the drone and its light itself. The drone only
    ///   hums; it neither moves along its route nor catches anyone until the scene hands it back or dismisses it.
    ///
    /// The Model child is only a placeholder: the final model and animation can replace its children without touching
    /// this script. The sound slot stays empty until the final sound is supplied.
    /// </summary>
    public sealed class SecurityDrone : MonoBehaviour
    {
        /// <summary>What the drone is doing.</summary>
        public enum DroneState
        {
            Dormant,
            Revealing,
            Searching,
            Pursuing,
            Holding,
            Exiting,
            Gone,
            Scripted
        }

        private const string CaughtTitle = "CONTAINED";

        // Only one catch at a time: two drones arriving together must not fail the room twice.
        private static float catchLockedUntil = -1f;

        //==================== REFERENCES =====================
        [Header("References")]
        [Tooltip("The player. Empty means the object with a PlaceholderPlayerController.")]
        [SerializeField] private PlaceholderPlayerController player;

        [Tooltip("The route the drone flies along.")]
        [SerializeField] private DroneRoute route;

        [Tooltip("The visible drone. Only its children are the placeholder model; replace them with the final model.")]
        [SerializeField] private Transform model;

        [Tooltip("The search light. Amber, the facility's security colour.")]
        [SerializeField] private Light searchLight;

        [Tooltip("Optional: the drone's mechanical hum, looping while it flies. Each drone starts at a random point of the clip (past Hum Skip), so two drones never sound alike.")]
        [SerializeField] private AudioSource humSlot;

        [Tooltip("Seconds at the start of the hum clip that are never used, such as a silent lead-in.")]
        [SerializeField, Min(0f)] private float humSkip = 7f;

        //==================== PLACE ON THE ROUTE =====================
        [Header("Place On The Route")]
        [Tooltip("Where the drone waits until it is activated, as a distance along the route.")]
        [SerializeField, Min(0f)] private float startDistance;

        [Tooltip("Extra distance behind the lead drone, so two drones do not fly inside each other.")]
        [SerializeField, Min(0f)] private float slotBehind;

        [Tooltip("Height added to the route, so drones fly at slightly different heights.")]
        [SerializeField] private float heightOffset;

        //==================== SEARCH =====================
        [Header("Search")]
        [SerializeField, Min(0f)] private float searchSpeed = 3f;

        [Tooltip("The player is found within this distance along the route, with a clear line of sight.")]
        [SerializeField, Min(1f)] private float detectRange = 20f;

        [Tooltip("Shortest search before the pursuit starts, in seconds, so the drone is seen looking before it hunts.")]
        [SerializeField, Min(0f)] private float minSearchSeconds = 1.5f;

        //==================== PURSUIT =====================
        [Header("Pursuit")]
        [Tooltip("Speed while pursuing, in units per second. The player walks at 6 and runs at 7.6.")]
        [SerializeField, Min(0f)] private float pursuitSpeed = 6.6f;

        [Tooltip("Speed while further back than Leash Gap but in view: a little faster than the player's run of 7.6, so the drone stays on screen behind a running player.")]
        [SerializeField, Min(0f)] private float chaseSpeed = 8.2f;

        [Tooltip("Speed while catching up out of view.")]
        [SerializeField, Min(0f)] private float catchUpSpeed = 11f;

        [Tooltip("Further behind than this the drone speeds up: Chase Speed in view, Catch Up Speed out of view.")]
        [SerializeField, Min(1f)] private float leashGap = 7f;

        [Tooltip("The drone catches the player when it is this close along the route...")]
        [SerializeField, Min(0.1f)] private float captureGap = 2.5f;

        [Tooltip("...for this many seconds in a row.")]
        [SerializeField, Min(0.1f)] private float captureSeconds = 1f;

        [Tooltip("Past this distance along the route the player is climbing: the drone also catches them by touching them.")]
        [FormerlySerializedAs("captureUntil")]
        [SerializeField] private float climbFrom = float.PositiveInfinity;

        [Tooltip("How close the drone must come to the middle of a climbing player to touch them, in world units.")]
        [SerializeField, Min(0.1f)] private float touchDistance = 1.2f;

        [Tooltip("After a room is restarted, the drone waits this far behind the room's start.")]
        [SerializeField, Min(0f)] private float resetGap = 12f;

        //==================== TRAIL AND EXIT =====================
        [Header("Exit")]
        [SerializeField, Min(0f)] private float exitSpeed = 7f;

        [Tooltip("A drone that is out of view when it leaves starts this far outside the edge of the view, however far behind it was left. 0: from where it waits.")]
        [SerializeField, Min(0f)] private float exitLead;

        [Tooltip("Optional: leaves level with this drone instead of behind it, so both come into view together.")]
        [SerializeField] private SecurityDrone exitBeside;

        [Tooltip("Where it flies beside that drone, so the two do not overlap.")]
        [SerializeField] private Vector3 exitBesideOffset = new Vector3(0f, 1.3f, 0.8f);

        [Tooltip("At the endpoint, a drone further back than this (plus 8) waits this far behind instead, out of view.")]
        [SerializeField, Min(0f)] private float holdBehind = 28f;

        //==================== MOTION =====================
        [Header("Motion")]
        [Tooltip("How far the drone bobs up and down, in world units.")]
        [SerializeField, Min(0f)] private float bob = 0.12f;

        [Tooltip("How much lower it flies when right behind the player, reaching for them.")]
        [SerializeField, Min(0f)] private float reachDown = 1.2f;

        //==================== DEBUG =====================
        [Header("Debug")]
        [SerializeField] private bool logDrone;

        [Header("Patrol")]
        [Tooltip("For a scene without a player, such as the main menu: fly the route back and forth, searching, from the start.")]
        [SerializeField] private bool patrol;

        [Tooltip("Seconds the patrol waits at each end of the route, looking around.")]
        [SerializeField, Min(0f)] private float patrolPause = 2f;

        [Tooltip("How far the patrol drifts off its route as it floats, in world units.")]
        [SerializeField, Min(0f)] private float patrolFloat = 0.35f;

        [Tooltip("How far the patrol leans into its moves (and back as it stops), in degrees.")]
        [SerializeField, Min(0f)] private float patrolLean = 7f;

        [Tooltip("Seconds between the patrol's curious stops (a random time in this range).")]
        [SerializeField] private Vector2 curiousEvery = new Vector2(7f, 13f);

        [Tooltip("Seconds a curious stop lasts (a random time in this range).")]
        [SerializeField] private Vector2 curiousSeconds = new Vector2(3f, 5f);

        [Tooltip("How far the patrol leans in toward what it is looking at, in world units.")]
        [SerializeField, Min(0f)] private float curiousLeanIn = 0.6f;

        [Tooltip("What the patrol stops to look at. Empty means the main camera.")]
        [SerializeField] private Transform[] patrolInterests = new Transform[0];

        [Header("Reveal")]
        [Tooltip("How far along the route the drone comes while revealing (down out of the hatch).")]
        [SerializeField, Min(0f)] private float revealDistance = 6.2f;

        [SerializeField, Min(0f)] private float revealSpeed = 2.2f;

        [ReadOnly, SerializeField] private DroneState state = DroneState.Dormant;
        [ReadOnly, SerializeField] private float routeDistance;
        [ReadOnly, SerializeField] private float playerDistance;
        [ReadOnly, SerializeField] private float gap;
        [ReadOnly, SerializeField] private int catches;

        private readonly List<RoomReset> rooms = new List<RoomReset>();
        private readonly List<Renderer> renderers = new List<Renderer>();
        private readonly Plane[] frustum = new Plane[6];
        private float stateSeconds;
        private float captureTimer;
        private Vector3 exitOffset;
        private float playerDistanceHint = -1f;
        private float bobPhase;
        private bool patrolForward = true;
        private float reach;
        private float patrolSpeed;
        private bool lookedAtEnd;
        private bool posed;
        private Quaternion bodyAim;
        private Quaternion lightAim;
        private float patrolNoise;
        private float noiseSeed;
        private float nextCurious;
        private float curiousLeft;
        private float curiousWeight;
        private float curiousTilt;
        private Transform curiousAt;
        private Vector3 floatOffset;
        private Vector3 leanIn;
        private Vector3 leanAim;

        public DroneState State => state;

        /// <summary>How far along the route the drone is.</summary>
        public float RouteDistance => routeDistance;

        /// <summary>How far ahead of the drone the player is, along the route.</summary>
        public float Gap => gap;

        public float PursuitSpeed => pursuitSpeed;

        public float CaptureGap => captureGap;

        public float CaptureSeconds => captureSeconds;

        public int Catches => catches;

        public DroneRoute Route => route;

        /// <summary>The search light, for a scripted scene that aims it itself.</summary>
        public Light SearchLight => searchLight;

        /// <summary>The visible drone, for a scripted scene that turns it itself.</summary>
        public Transform Model => model;

        /// <summary>On patrol: what the drone has stopped to look at right now, or nothing.</summary>
        public Transform CuriousAbout => curiousAt;

        //==================== LIFECYCLE =====================
        private void Awake()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlaceholderPlayerController>();
            }

            if (model != null)
            {
                model.GetComponentsInChildren(true, renderers);
            }

            bobPhase = Random.Range(0f, Mathf.PI * 2f);
            patrolNoise = Random.Range(0f, 100f);
            noiseSeed = Random.Range(0f, 100f);
            nextCurious = Random.Range(curiousEvery.x, curiousEvery.y);
        }

        private void Start()
        {
            foreach (RoomReset room in FindObjectsByType<RoomReset>(FindObjectsSortMode.None))
            {
                RoomReset captured = room;
                rooms.Add(room);
                room.WasReset += () => OnRoomReset(captured);
            }

            routeDistance = startDistance;
            Place(0f);
            SetLight(false);
        }

        private void Update()
        {
            if (patrol)
            {
                Patrol(Time.deltaTime);
                return;
            }

            if (player == null || route == null || state == DroneState.Dormant || state == DroneState.Gone || state == DroneState.Scripted)
            {
                return;
            }

            // While the view is dark for a restart or a level change, the drones wait where they are.
            FacilityUI ui = FacilityUI.Current;
            float dt = ui != null && (ui.IsReturning || ui.IsLeaving) ? 0f : Time.deltaTime;
            stateSeconds += dt;
            playerDistance = route.DistanceOf(player.transform.position + Vector3.up, playerDistanceHint, 14f);
            playerDistanceHint = playerDistance;
            gap = playerDistance - routeDistance;

            switch (state)
            {
                case DroneState.Revealing:
                    routeDistance = Mathf.MoveTowards(routeDistance, Mathf.Min(revealDistance, Mathf.Max(playerDistance - slotBehind - captureGap, routeDistance)), revealSpeed * dt);
                    AimLight();
                    break;
                case DroneState.Searching:
                    Search(dt);
                    break;
                case DroneState.Pursuing:
                    Pursue(dt);
                    break;
                case DroneState.Exiting:
                    Exit(dt);
                    break;
            }

            Place(dt);
        }

        //==================== CONTROL =====================
        /// <summary>Brings the drone down out of its hatch, in view, without hunting yet.</summary>
        public void Reveal()
        {
            if (state != DroneState.Dormant)
            {
                return;
            }

            SetState(DroneState.Revealing);
            SetLight(true);
            PlayHum();
        }

        /// <summary>Starts the hunt: the drone searches for the player, then pursues.</summary>
        public void Activate()
        {
            if (state != DroneState.Dormant && state != DroneState.Revealing)
            {
                return;
            }

            bool wasDormant = state == DroneState.Dormant;
            SetState(DroneState.Searching);
            SetLight(true);
            if (wasDormant)
            {
                PlayHum();
            }
        }

        /// <summary>Starts the hum, if it is not already playing. Used by Reveal and Activate, and by scripted scenes that move the drone themselves.</summary>
        public void PlayHum()
        {
            if (humSlot == null || humSlot.clip == null || humSlot.isPlaying)
            {
                return;
            }

            float length = humSlot.clip.length;
            float from = Mathf.Min(humSkip, length * 0.5f);
            humSlot.time = Random.Range(from, Mathf.Max(from, length - 5f));
            humSlot.Play();
        }

        /// <summary>Stops the hum, for a drone that has left or been put back in its hatch.</summary>
        public void StopHum()
        {
            if (humSlot != null)
            {
                humSlot.Stop();
            }
        }

        /// <summary>
        /// Stops the drone for the endpoint. A drone left far behind (more than Hold Behind plus a margin, for example after
        /// Continue straight to the platform) first moves to Hold Behind, but only while it is out of view.
        /// </summary>
        public void Hold()
        {
            if (state == DroneState.Dormant || state == DroneState.Gone)
            {
                return;
            }

            if (route != null && !IsVisible())
            {
                float behind = route.DistanceOf(player.transform.position + Vector3.up) - routeDistance;
                if (behind > holdBehind + 8f)
                {
                    PlaceBehindPlayer(holdBehind);
                }
            }

            SetState(DroneState.Holding);
        }

        /// <summary>Sends the drone along the rest of the route, whatever the player is doing.</summary>
        public void BeginExit()
        {
            if (state == DroneState.Gone)
            {
                return;
            }

            if (exitLead > 0f && route != null && !IsVisible())
            {
                routeDistance = Mathf.Max(routeDistance, EdgeOfViewAhead() - exitLead);
                Place(0f);
            }

            SetLight(true);
            SetState(DroneState.Exiting);
        }

        // Where the rest of the route first comes into view, as a distance along it. The drone's own place when it never does.
        private float EdgeOfViewAhead()
        {
            Camera view = Camera.main;
            if (view == null)
            {
                return routeDistance;
            }

            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            for (float along = routeDistance; along < route.Length; along += 0.5f)
            {
                if (GeometryUtility.TestPlanesAABB(frustum, new Bounds(route.PointAt(along), Vector3.one)))
                {
                    return along;
                }
            }

            return routeDistance;
        }

        /// <summary>
        /// Hands the drone to a scripted scene, which then moves it and aims its light itself. The light comes on and the
        /// hum plays; the drone no longer follows its route or catches anyone.
        /// </summary>
        public void BeginScripted()
        {
            if (state == DroneState.Gone)
            {
                return;
            }

            SetState(DroneState.Scripted);
            SetLight(true);
            PlayHum();
        }

        /// <summary>Takes the drone out of the level: light off, hum stopped, model hidden.</summary>
        public void Dismiss()
        {
            SetState(DroneState.Gone);
            SetLight(false);
            if (model != null)
            {
                model.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Puts the drone Behind units behind the player along the route, pursuing (or, with Search Again, looking for the
        /// player first, as after a restart). Only for a moment the view is dark or the drone is out of sight.
        /// </summary>
        public void PlaceBehindPlayer(float behind)
        {
            PlaceBehindPlayer(behind, false);
        }

        /// <inheritdoc cref="PlaceBehindPlayer(float)"/>
        public void PlaceBehindPlayer(float behind, bool searchAgain)
        {
            if (state == DroneState.Dormant || state == DroneState.Gone || route == null)
            {
                return;
            }

            playerDistance = route.DistanceOf(player.transform.position + Vector3.up);
            playerDistanceHint = playerDistance;
            routeDistance = Mathf.Max(playerDistance - behind - slotBehind, 0f);
            captureTimer = 0f;
            reach = 0f;
            SetState(searchAgain ? DroneState.Searching : DroneState.Pursuing);
            Place(0f);
        }

        //==================== BEHAVIOUR =====================
        // Once it has searched for a moment, it hunts when it sees the player, or when the player has got further away than
        // it can see: the alarm is raised, so it follows the route after them instead of drifting behind (as after a
        // restart, when a running player is out of range before the search is over).
        private void Search(float dt)
        {
            routeDistance = Mathf.Min(routeDistance + searchSpeed * dt, Mathf.Max(playerDistance - slotBehind - captureGap, routeDistance));
            SweepLight();
            if (stateSeconds >= minSearchSeconds && (gap > detectRange || SeesPlayer()))
            {
                SetState(DroneState.Pursuing);
            }
        }

        // Back and forth along the route, easing in and out, with a pause at each end and curious stops on the way; no
        // player involved.
        private void Patrol(float dt)
        {
            if (route == null)
            {
                return;
            }

            if (searchLight != null && !searchLight.enabled)
            {
                SetLight(true);
            }

            stateSeconds += dt;
            float target = patrolForward ? route.Length : 0f;
            float remaining = Mathf.Abs(target - routeDistance);
            float wantedSpeed = 0f;
            if (curiousLeft > 0f)
            {
                curiousLeft -= dt;
                if (curiousLeft <= 0f)
                {
                    curiousAt = null;
                    nextCurious = Random.Range(curiousEvery.x, curiousEvery.y);
                }
            }
            else if (stateSeconds >= patrolPause)
            {
                // Eases out of the stop and into the next one.
                wantedSpeed = searchSpeed * Mathf.Clamp(remaining / 4f, 0.12f, 1f);
                nextCurious -= dt;
                if (nextCurious <= 0f && remaining > 3f)
                {
                    BeginCurious();
                }
            }
            else if (!lookedAtEnd && stateSeconds > 0.5f)
            {
                // Waiting at the end of the route, it takes one slow look at something.
                lookedAtEnd = true;
                BeginCurious();
                curiousLeft = Mathf.Max(curiousLeft, patrolPause);
            }

            patrolSpeed = Mathf.MoveTowards(patrolSpeed, wantedSpeed, searchSpeed * 0.4f * dt);
            routeDistance = Mathf.MoveTowards(routeDistance, target, patrolSpeed * dt);
            if (Mathf.Approximately(routeDistance, target))
            {
                patrolForward = !patrolForward;
                stateSeconds = 0f;
                patrolSpeed = 0f;
                lookedAtEnd = false;
            }

            // Floating: a slow drift off the route, and a lean in toward whatever it is looking at.
            patrolNoise += dt * 0.1f;
            Vector3 drift = new Vector3(Noise(0f), Noise(17f) * 0.8f, Noise(43f)) * patrolFloat;
            curiousWeight = Mathf.MoveTowards(curiousWeight, curiousAt != null ? 1f : 0f, dt * 0.7f);
            Vector3 wantedLean = Vector3.zero;
            if (curiousAt != null)
            {
                Vector3 to = curiousAt.position - transform.position;
                if (to.sqrMagnitude > 0.01f)
                {
                    wantedLean = to.normalized * curiousLeanIn;
                }
            }

            leanAim = Vector3.Lerp(leanAim, wantedLean, 1f - Mathf.Exp(-1.2f * dt));
            leanIn = Vector3.Lerp(leanIn, leanAim, 1f - Mathf.Exp(-1.2f * dt));
            floatOffset = drift + leanIn;

            PatrolLight(dt);

            Place(dt);
            if (dt > 0f)
            {
                PosePatrol(dt);
            }
        }

        private void BeginCurious()
        {
            Transform picked = null;
            if (patrolInterests != null && patrolInterests.Length > 0)
            {
                for (int tries = 0; tries < 4 && picked == null; tries++)
                {
                    Transform t = patrolInterests[Random.Range(0, patrolInterests.Length)];
                    if (t != null && t != transform && t.gameObject.activeInHierarchy)
                    {
                        picked = t;
                    }
                }
            }

            if (picked == null && Camera.main != null)
            {
                picked = Camera.main.transform;
            }

            if (picked == null)
            {
                nextCurious = Random.Range(curiousEvery.x, curiousEvery.y);
                return;
            }

            curiousAt = picked;
            curiousLeft = Random.Range(curiousSeconds.x, curiousSeconds.y);
            curiousTilt = (Random.value < 0.5f ? -1f : 1f) * Random.Range(6f, 12f);
        }

        // The point it looks at: a camera is looked at but lit only on the floor in front of it, so the view is never
        // blinded; anything else is lit directly.
        private Vector3 CuriousPoint(out bool isCamera)
        {
            isCamera = curiousAt.GetComponent<Camera>() != null;
            if (!isCamera)
            {
                return curiousAt.position + Vector3.up * 0.8f;
            }

            Vector3 flat = curiousAt.position - transform.position;
            flat.y = 0f;
            return transform.position + flat.normalized * 3.5f + Vector3.down * 4f;
        }

        // A slow sweep of the floor, blended toward whatever caught its eye; it always glides from one to the other.
        private void PatrolLight(float dt)
        {
            if (searchLight == null)
            {
                return;
            }

            float swing = Mathf.Sin(Time.time * 0.55f + bobPhase) * 30f;
            Quaternion sweep = Quaternion.Euler(60f + swing * 0.3f, 90f + swing, 0f);
            Quaternion wanted = sweep;
            if (curiousAt != null || curiousWeight > 0f)
            {
                Vector3 to = (curiousAt != null ? CuriousPoint(out _) : searchLight.transform.position + searchLight.transform.forward) - searchLight.transform.position;
                if (to.sqrMagnitude > 0.01f)
                {
                    wanted = Quaternion.Slerp(sweep, Quaternion.LookRotation(to), Mathf.SmoothStep(0f, 1f, curiousWeight));
                }
            }

            searchLight.transform.rotation = Glide(ref lightAim, searchLight.transform.rotation, wanted, 1.6f, 60f, dt);
        }

        // The body: faces where it is going, leans into speeding up and back when slowing, rocks gently as it floats,
        // and turns to whatever caught its eye with its head tilted.
        private void PosePatrol(float dt)
        {
            if (model == null)
            {
                return;
            }

            Vector3 heading = route.DirectionAt(routeDistance) * (patrolForward ? 1f : -1f);
            float side = Mathf.Abs(heading.x) > 0.2f ? Mathf.Sign(heading.x) : 1f;
            float speedShare = searchSpeed > 0f ? patrolSpeed / searchSpeed : 0f;
            float yaw = (side > 0f ? 90f : -90f) + Noise(71f) * 5f;
            float pitch = 4f + speedShare * patrolLean + Noise(89f) * 2f;
            float roll = Noise(97f) * 3f;
            Quaternion travel = Quaternion.Euler(pitch, yaw, roll);

            Quaternion wanted = travel;
            if (curiousAt != null || curiousWeight > 0f)
            {
                Vector3 look = curiousAt != null ? curiousAt.position - transform.position : model.forward;
                Vector3 flat = new Vector3(look.x, 0f, look.z);
                if (flat.sqrMagnitude > 0.01f)
                {
                    float lookPitch = Mathf.Clamp(-Mathf.Atan2(look.y, flat.magnitude) * Mathf.Rad2Deg, -25f, 30f);
                    Quaternion curious = Quaternion.LookRotation(flat) * Quaternion.Euler(lookPitch, 0f, curiousTilt);
                    wanted = Quaternion.Slerp(travel, curious, Mathf.SmoothStep(0f, 1f, curiousWeight));
                }
            }

            model.rotation = Glide(ref bodyAim, model.rotation, wanted, 1.5f, 80f, dt);
        }

        // Two smoothings in a row, so a turn starts gently as well as ending gently, and never faster than Max Degrees
        // per second: no sudden starts.
        private Quaternion Glide(ref Quaternion aim, Quaternion current, Quaternion wanted, float rate, float maxDegrees, float dt)
        {
            if (!posed)
            {
                bodyAim = model != null ? model.rotation : Quaternion.identity;
                lightAim = searchLight != null ? searchLight.transform.rotation : Quaternion.identity;
                posed = true;
            }

            float blend = 1f - Mathf.Exp(-rate * dt);
            aim = Quaternion.Slerp(aim, wanted, blend);
            Quaternion next = Quaternion.Slerp(current, aim, blend);
            return Quaternion.RotateTowards(current, next, maxDegrees * dt);
        }

        private float Noise(float lane)
        {
            return (Mathf.PerlinNoise(patrolNoise, lane + noiseSeed) - 0.5f) * 2f;
        }

        private void Pursue(float dt)
        {
            float wanted = playerDistance - slotBehind;
            float speed = gap - slotBehind > leashGap ? (IsVisible() ? chaseSpeed : catchUpSpeed) : pursuitSpeed;
            routeDistance = Mathf.Min(routeDistance + speed * dt, Mathf.Max(wanted - 0.5f, routeDistance));
            AimLight();

            // Reaching down for the player when right behind them.
            float closeness = Mathf.Clamp01(1f - (gap - slotBehind) / (captureGap * 2f));
            reach = Mathf.MoveTowards(reach, closeness * reachDown, 2f * dt);

            bool inReach = gap - slotBehind <= captureGap && gap > -1f && ControlIsWithPlayer();
            captureTimer = inReach ? captureTimer + dt : 0f;
            if (captureTimer >= captureSeconds || TouchesClimber())
            {
                Catch();
            }
        }

        private void Exit(float dt)
        {
            routeDistance += exitSpeed * dt;
            if (exitBeside != null)
            {
                routeDistance = Mathf.MoveTowards(routeDistance, Mathf.Max(exitBeside.routeDistance, routeDistance), exitSpeed * dt);
                exitOffset = Vector3.MoveTowards(exitOffset, exitBesideOffset, 4f * dt);
            }

            reach = Mathf.MoveTowards(reach, 0f, 2f * dt);
            SweepLight();
            if (routeDistance >= route.Length)
            {
                routeDistance = route.Length;
                SetState(DroneState.Gone);
                SetLight(false);
                if (model != null)
                {
                    model.gameObject.SetActive(false);
                }
            }
        }

        // On the walls there is no floor to be cornered on: a drone that reaches the climbing player has them.
        private bool TouchesClimber()
        {
            return playerDistance > climbFrom
                   && ControlIsWithPlayer()
                   && Vector3.Distance(transform.position, player.transform.position + Vector3.up) <= touchDistance;
        }

        private bool ControlIsWithPlayer()
        {
            FacilityUI ui = FacilityUI.Current;
            if (ui != null && (ui.IsReturning || ui.IsLeaving || ui.IsCutscene || ui.IsPaused || ui.IsEnding))
            {
                return false;
            }

            return player.isActiveAndEnabled && !player.ControlLocked;
        }

        private void Catch()
        {
            captureTimer = 0f;
            if (Time.unscaledTime < catchLockedUntil)
            {
                return;
            }

            catchLockedUntil = Time.unscaledTime + 2f;
            catches++;
            RoomReset room = RoomReset.FindContaining(player.transform.position + Vector3.up);
            if (logDrone)
            {
                Debug.Log($"[{nameof(SecurityDrone)}] '{name}' caught the player in '{(room != null ? room.name : "no room")}'.", this);
            }

            SlowMotionMoment.CancelActive();
            if (room != null)
            {
                room.Fail(CaughtTitle);
            }
        }

        // The view is dark while a room restarts, so the drone simply waits behind the room's start again.
        private void OnRoomReset(RoomReset room)
        {
            if (state == DroneState.Dormant || state == DroneState.Revealing || state == DroneState.Gone || state == DroneState.Holding || state == DroneState.Exiting || state == DroneState.Scripted)
            {
                return;
            }

            // The chase starts over: the drones wait behind the room's start and have to find the player again.
            PlaceBehindPlayer(resetGap, true);
            if (logDrone)
            {
                Debug.Log($"[{nameof(SecurityDrone)}] '{room.name}' restarted; '{name}' waits {resetGap + slotBehind:F0} behind.", this);
            }
        }

        //==================== SEEING =====================
        private bool SeesPlayer()
        {
            Vector3 from = transform.position;
            Vector3 to = player.transform.position + Vector3.up;
            if (!Physics.Linecast(from, to, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            return hit.collider.transform.IsChildOf(player.transform);
        }

        /// <summary>True while any part of the drone is inside the main camera's view.</summary>
        public bool IsVisible()
        {
            Camera view = Camera.main;
            if (view == null)
            {
                return false;
            }

            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            if (renderers.Count == 0)
            {
                return GeometryUtility.TestPlanesAABB(frustum, new Bounds(transform.position, Vector3.one));
            }

            foreach (Renderer r in renderers)
            {
                if (r != null && r.enabled && GeometryUtility.TestPlanesAABB(frustum, r.bounds))
                {
                    return true;
                }
            }

            return false;
        }

        //==================== LOOK =====================
        private void Place(float dt)
        {
            if (route == null)
            {
                return;
            }

            bobPhase += dt * 2.4f;
            Vector3 at = route.PointAt(routeDistance) + Vector3.up * (heightOffset + Mathf.Sin(bobPhase) * bob - reach) + exitOffset + (patrol ? floatOffset : Vector3.zero);
            transform.position = at;
            if (model != null && !patrol)
            {
                Vector3 heading = route.DirectionAt(routeDistance);
                float side = Mathf.Abs(heading.x) > 0.2f ? Mathf.Sign(heading.x) : (player != null ? Mathf.Sign(player.transform.position.x - at.x + 0.001f) : 1f);
                Quaternion wanted = Quaternion.Euler(heading.y > 0.7f ? -20f : 8f, side > 0f ? 90f : -90f, 0f);
                model.rotation = dt > 0f ? Quaternion.Slerp(model.rotation, wanted, 1f - Mathf.Exp(-6f * dt)) : wanted;
            }
        }

        private void SweepLight()
        {
            if (searchLight == null)
            {
                return;
            }

            float swing = Mathf.Sin(Time.time * 1.3f + bobPhase) * 35f;
            searchLight.transform.rotation = Quaternion.Euler(60f + swing * 0.4f, 90f + swing, 0f);
        }

        private void AimLight()
        {
            if (searchLight == null || player == null)
            {
                return;
            }

            Vector3 to = player.transform.position + Vector3.up - searchLight.transform.position;
            if (to.sqrMagnitude > 0.01f)
            {
                searchLight.transform.rotation = Quaternion.Slerp(searchLight.transform.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-8f * Time.deltaTime));
            }
        }

        private void SetLight(bool on)
        {
            if (searchLight != null)
            {
                searchLight.enabled = on;
            }
        }

        private void SetState(DroneState next)
        {
            if (logDrone && next != state)
            {
                Debug.Log($"[{nameof(SecurityDrone)}] '{name}' {state} -> {next} at {routeDistance:F1} (player {playerDistance:F1}).", this);
            }

            state = next;
            stateSeconds = 0f;
            captureTimer = 0f;
            if (next == DroneState.Gone || next == DroneState.Dormant)
            {
                StopHum();
            }
        }
    }
}
