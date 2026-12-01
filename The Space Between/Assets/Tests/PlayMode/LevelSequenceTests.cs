using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TheSpaceBetween.Tests
{
    /// <summary>
    /// The eight story levels: each loads on its own with the interface and a checkpoint per room, its exit leads to the
    /// next with the agreed loading line, each level's own beat works (the swap through glass, the door that opens by
    /// itself, the lit cell remembered for the exterior, the core going down), the slow-motion moments only play where
    /// they are authored and always give time back, and the drone strike at the very end leads into the ending.
    /// </summary>
    public class LevelSequenceTests : InputTestFixture
    {
        private const string Level00 = "L00_Opening";
        private const string Level01 = "L01_SectorPursuit";
        private const string Level02 = "L02_ResearchFacility";
        private const string Level03 = "L03_ObservationSection";
        private const string Level04 = "L04_ContainmentWing";
        private const string Level05 = "L05_ContainmentBreach";
        private const string Level06 = "L06_CentralCore";
        private const string Level07 = "L07_Ascent";
        private const string Level08 = "L08_Exterior";

        // Each level, the one after it, its loading line, and whether the change is the pale (daylight) one.
        private static readonly (string scene, string next, string message, bool bright)[] Chain =
        {
            (Level01, Level03, "ACCESSING SECTOR", false),
            (Level02, Level03, "ACCESSING SECTOR", false),
            (Level03, Level04, "WHAT IS GOING ON?", false),
            (Level04, Level05, "", false),
            (Level05, Level06, "WHO WAS I?", false),
            (Level06, Level07, "RESTORING SYSTEMS", false),
            (Level07, Level08, "", true),
        };
        private static readonly string[] ProgressKeys =
        {
            "TheSpaceBetween.Progress.Scene", "TheSpaceBetween.Progress.Level", "TheSpaceBetween.Progress.Room", "TheSpaceBetween.Progress.Flags"
        };

        private readonly System.Collections.Generic.Dictionary<string, string> savedProgress = new System.Collections.Generic.Dictionary<string, string>();
        private Keyboard keyboard;
        private Mouse mouse;
        private PlaceholderPlayerController player;
        private SwapAbility ability;

        public override void Setup()
        {
            base.Setup();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            savedProgress.Clear();
            foreach (string key in ProgressKeys)
            {
                if (PlayerPrefs.HasKey(key))
                {
                    savedProgress[key] = key.EndsWith("Level") || key.EndsWith("Room") ? "i" + PlayerPrefs.GetInt(key) : "s" + PlayerPrefs.GetString(key);
                }
            }
        }

        [UnityTearDown]
        public IEnumerator UnloadScenes()
        {
            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;
            foreach (string key in ProgressKeys)
            {
                PlayerPrefs.DeleteKey(key);
                if (savedProgress.TryGetValue(key, out string value))
                {
                    if (value[0] == 'i')
                    {
                        PlayerPrefs.SetInt(key, int.Parse(value.Substring(1)));
                    }
                    else
                    {
                        PlayerPrefs.SetString(key, value.Substring(1));
                    }
                }
            }

            var loaded = new System.Collections.Generic.List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                loaded.Add(SceneManager.GetSceneAt(i));
            }

            SceneManager.SetActiveScene(SceneManager.CreateScene("Empty After Level Sequence"));
            foreach (Scene scene in loaded)
            {
                if (scene.isLoaded)
                {
                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }
        }

        //==================== HELPERS =====================
        private IEnumerator Load(string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            yield return null;
            Gather();
            yield return WaitReal(0.5f);
            yield return WaitForTheWalkIn();
        }

        // A level that opens on the protagonist walking in (L03): tests of the level itself start once control is back.
        private IEnumerator WaitForTheWalkIn()
        {
            WalkIn walkIn = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            if (walkIn != null)
            {
                yield return WaitRealUntil(() => walkIn.Finished, 20f);
                Assert.IsTrue(walkIn.Finished, $"The walk in hands control back. Stage {walkIn.Stage}");
                yield return WaitReal(0.3f);
            }
        }

        private void Gather()
        {
            player = Object.FindAnyObjectByType<PlaceholderPlayerController>(FindObjectsInactive.Include);
            Assert.NotNull(player, "The level needs a player.");
            ability = player.GetComponent<SwapAbility>();
        }

        private float X => player.transform.position.x;

        // L01 opens with the First Gate cutscene; tests of the level itself start once it has handed control back.
        private IEnumerator WaitForTheGate()
        {
            FirstGateSequence gate = Object.FindAnyObjectByType<FirstGateSequence>(FindObjectsInactive.Include);
            if (gate != null)
            {
                yield return WaitRealUntil(() => gate.Finished, 30f);
                Assert.IsTrue(gate.Finished, $"The First Gate hands control back. Stage {gate.Stage}");
                yield return WaitReal(0.3f);
            }
        }

        // Loads the opening with the player already standing in the corridor, as Continue would: the cinematic is skipped.
        private IEnumerator LoadOpeningPastTheAwakening()
        {
            UnityEngine.Events.UnityAction<Scene, LoadSceneMode> place = (scene, mode) =>
            {
                Transform stand = FindNamed("Stand Point").transform;
                var p = Object.FindAnyObjectByType<PlaceholderPlayerController>(FindObjectsInactive.Include);
                CharacterController body = p.GetComponent<CharacterController>();
                body.enabled = false;
                p.transform.position = stand.position + new Vector3(0f, 0.97f, 0f);
                body.enabled = true;
            };
            SceneManager.sceneLoaded += place;
            yield return SceneManager.LoadSceneAsync(Level00, LoadSceneMode.Single);
            SceneManager.sceneLoaded -= place;
            yield return null;
            Gather();
            yield return WaitReal(0.6f);
            Assert.IsTrue(Object.FindAnyObjectByType<OpeningSequence>(FindObjectsInactive.Include).Skipped, "Starting past the chamber skips the cinematic.");
        }

        private static string ActiveCamera()
        {
            var brain = Object.FindAnyObjectByType<Unity.Cinemachine.CinemachineBrain>(FindObjectsInactive.Include);
            return brain != null && brain.ActiveVirtualCamera != null ? brain.ActiveVirtualCamera.Name : null;
        }

        // The start and end of the first gap in the floor after a point: where the floor gives way, and where it comes back.
        private static Vector2 GapAfter(float x)
        {
            float start = float.NaN;
            for (float at = x; at < x + 60f; at += 0.05f)
            {
                bool floor = FloorBelow(at, 3f) > -0.5f;
                if (float.IsNaN(start) && !floor)
                {
                    start = at;
                }
                else if (!float.IsNaN(start) && floor)
                {
                    return new Vector2(start, at);
                }
            }

            Assert.Fail($"No gap after x {x}.");
            return Vector2.zero;
        }

        // Moves towards a gap's edge, walking or running, and jumps as the feet reach it. True when the far side is reached.
        private IEnumerator JumpGap(Vector2 gap, bool run, System.Action<bool> result)
        {
            Teleport(new Vector3(gap.x - 7f, 1.0f, 0f));
            yield return WaitReal(0.5f);
            if (run)
            {
                yield return HoldRun();
            }
            else
            {
                Press(keyboard.dKey);
            }

            yield return WaitRealUntil(() => X >= gap.x - 0.3f, 4f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => (player.IsGrounded && X > gap.x + 0.5f) || player.transform.position.y < -1.5f, 3f);
            yield return ReleaseAll();
            result(player.IsGrounded && X >= gap.y && player.transform.position.y > -0.5f);
        }

        private void Teleport(Vector3 at)
        {
            CharacterController body = player.GetComponent<CharacterController>();
            body.enabled = false;
            player.transform.position = at;
            body.enabled = true;
            Physics.SyncTransforms();
        }

        private static IEnumerator WaitReal(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
        }

        private static IEnumerator WaitRealUntil(System.Func<bool> condition, float limitSeconds)
        {
            float end = Time.realtimeSinceStartup + limitSeconds;
            while (!condition() && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
        }

        private IEnumerator Tap(ButtonControl key)
        {
            Press(key);
            yield return null;
            Release(key);
            yield return null;
        }

        // One key per frame: two presses queued in the same frame would overwrite each other on the test keyboard.
        private IEnumerator HoldRun()
        {
            Press(keyboard.dKey);
            yield return null;
            Press(keyboard.leftShiftKey);
            yield return null;
        }

        private IEnumerator ReleaseAll()
        {
            Release(keyboard.leftShiftKey);
            Release(keyboard.dKey);
            Release(keyboard.aKey);
            yield return null;
        }

        private IEnumerator WalkTo(float x)
        {
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X >= x, 8f);
            yield return ReleaseAll();
            yield return WaitReal(0.3f);
        }

        // Presses whatever the swap is bound to on the mouse or keyboard, so the test follows a change of binding.
        private ButtonControl SwapButton()
        {
            foreach (InputBinding binding in ability.SwapAction.bindings)
            {
                string path = binding.effectivePath;
                if (path == "<Mouse>/leftButton")
                {
                    return mouse.leftButton;
                }

                if (path.StartsWith("<Keyboard>/"))
                {
                    return (ButtonControl)keyboard[path.Substring("<Keyboard>/".Length)];
                }
            }

            Assert.Fail("The swap has no keyboard or mouse binding.");
            return null;
        }

        private string Describe()
        {
            return $"input {player.MoveAction.ReadValue<float>()}, grounded {player.IsGrounded}, locked {player.ControlLocked}, enabled {player.enabled}, "
                + $"frozen {player.GetComponent<Swappable>().IsFrozen}, hold {GameplayHold.Active}, timeScale {Time.timeScale}, velocity {player.Velocity}, "
                + $"keyboard D {keyboard.dKey.isPressed}, current keyboard is the test's {Keyboard.current == keyboard}";
        }

        private IEnumerator SwapWith(Swappable target)
        {
            Camera view = Camera.main;
            for (int i = 0; i < 3; i++)
            {
                Set(mouse.position, (Vector2)view.WorldToScreenPoint(target.Center));
                yield return null;
            }

            yield return Tap(SwapButton());
            yield return WaitRealUntil(() => !ability.IsGesturing && !ability.IsSwapping, 3f);
            yield return WaitReal(0.4f);
        }

        private static AccessDoor ExitDoorOf(Component inRoom)
        {
            foreach (AccessDoor door in inRoom.GetComponentInParent<GeneratedRoom>(true).GetComponentsInChildren<AccessDoor>(true))
            {
                if (door.name.Contains("Exit Door"))
                {
                    return door;
                }
            }

            Assert.Fail("The room has no exit door.");
            return null;
        }

        // Rooms ahead of the player are switched off by Room Activation, so a probe of the floor somewhere else first switches
        // every room on (only for the probe: Room Activation switches them back by itself).
        private static float FloorBelow(float x, float fromY)
        {
            ShowAllRooms();
            return Physics.Raycast(new Vector3(x, fromY, 0f), Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : float.NaN;
        }

        //==================== LEVEL 1: SECTOR PURSUIT =====================
        private SecurityDrone[] Drones()
        {
            SecurityDrone[] drones = Object.FindObjectsByType<SecurityDrone>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
            System.Array.Sort(drones, (a, b) => string.CompareOrdinal(a.name, b.name));
            return drones;
        }

        private static void ShowAllRooms()
        {
            foreach (RoomActivation activation in Object.FindObjectsByType<RoomActivation>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                activation.ShowAll();
            }

            Physics.SyncTransforms();
        }

        // Like GameObject.Find, but also finds objects in rooms that are switched off because the player is not near them.
        private static GameObject FindNamed(string name)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                {
                    continue;
                }

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name == name)
                        {
                            return t.gameObject;
                        }
                    }
                }
            }

            return null;
        }

        private static Vector3 Marker(string name)
        {
            GameObject found = FindNamed(name);
            Assert.NotNull(found, $"The scene has '{name}'.");
            return found.transform.position;
        }

        // Puts the player at a marker on the floor (the marker is at the feet).
        private void TeleportToFeet(Vector3 feet)
        {
            Teleport(feet + new Vector3(0f, 0.97f, 0f));
        }

        [UnityTest]
        public IEnumerator Level01_StartsAtTheFirstGate_WithItsRoomsAsCheckpoints()
        {
            yield return Load(Level01);
            Assert.NotNull(FacilityUI.Current, "Every level has the Facility UI.");
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            Assert.AreEqual(5, session.Sections.Count, "Each part is a checkpoint: the gate, the corridor, the passage, the shaft, the platform.");
            Assert.IsTrue(session.Sections[0].Area.Contains(player.transform.position + Vector3.up), $"The player starts at the gate. At {player.transform.position}");
            yield return WaitForTheGate();
            Assert.IsTrue(player.IsGrounded && !player.ControlLocked, "The scene opens standing, with control: the fall is only in the final cutscene.");
            Animator animator = player.GetComponentInChildren<Animator>();
            Assert.IsFalse(animator.GetCurrentAnimatorStateInfo(0).IsName("Knockdown"));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator SectorPursuit_EnteringTheSector_TheGateShutsOnce_TheProtagonistTurnsToIt_ThenTheDronesComeOutBehind()
        {
            yield return Load(Level01);
            FirstGateSequence gate = Object.FindAnyObjectByType<FirstGateSequence>(FindObjectsInactive.Include);
            SectorEntry entry = Object.FindAnyObjectByType<SectorEntry>(FindObjectsInactive.Include);
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            SecurityDrone[] drones = Drones();
            Assert.AreEqual(2, drones.Length, "Two placeholder drones.");
            foreach (SecurityDrone drone in drones)
            {
                Assert.AreEqual(SecurityDrone.DroneState.Dormant, drone.State, "The drones wait in their hatch until the chase.");
            }

            yield return WaitRealUntil(() => entry.Stage == "Unsettled", 25f);
            Assert.AreEqual("Unsettled", entry.Stage, $"After the gate shuts, the protagonist turns to it. Gate {gate.Stage}, entry {entry.Stage}");
            Assert.AreEqual(AccessDoor.DoorState.Closed, FindNamed("First Gate").GetComponent<AccessDoor>().State, "The gate is shut, once.");
            Transform body = player.GetComponentInChildren<CharacterFacing>().transform;
            Assert.Greater(Vector3.Dot(body.forward, Vector3.left), 0.9f, "Facing back towards the gate.");
            yield return WaitReal(0.6f);
            Assert.IsTrue(player.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Unsettled"), "Unsettled: looking around.");
            Assert.IsFalse(player.enabled, "Still no control while the intercom plays.");

            yield return WaitRealUntil(() => gate.Stage == "Intercom", 10f);
            Assert.AreEqual("Intercom", gate.Stage, "The intercom slot has its moment.");
            yield return WaitRealUntil(() => entry.DronesRevealed, 6f);
            Assert.IsTrue(entry.DronesRevealed && !gate.Finished, "The drones show themselves during the intercom, before the chase.");
            yield return WaitReal(1.5f);
            bool revealedInView = false;
            foreach (SecurityDrone drone in drones)
            {
                Assert.AreEqual(SecurityDrone.DroneState.Revealing, drone.State, "Revealed, not hunting yet.");
                revealedInView |= drone.IsVisible();
            }

            Assert.IsTrue(revealedInView, "The player can see them behind the protagonist.");
            Assert.AreEqual(0, drones[0].Catches + drones[1].Catches, "No catching before control returns.");
            yield return WaitRealUntil(() => gate.Finished, 15f);
            yield return WaitRealUntil(() => drones[0].State != SecurityDrone.DroneState.Dormant, 3f);
            foreach (SecurityDrone drone in drones)
            {
                Assert.AreNotEqual(SecurityDrone.DroneState.Dormant, drone.State, "Control is back and the drones come out.");
                Assert.Less(drone.transform.position.x, X, "They come from behind.");
            }

            yield return WaitRealUntil(() => Vector3.Dot(body.forward, Vector3.right) > 0.9f, 2f);
            Assert.Greater(Vector3.Dot(body.forward, Vector3.right), 0.9f, "The protagonist has turned to the corridor.");
            Assert.IsTrue(player.enabled && !player.ControlLocked && !FacilityUI.Current.IsCutscene, "Control is back.");
            yield return WaitRealUntil(() => guide.CurrentHint == "Run Don't Stop", 2f);
            Assert.AreEqual("RUN. DON'T STOP.", guide.CurrentHintText, "The chase prompt.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator SectorPursuit_StandingStill_TheDronesCloseIn_CatchWithContained_AndTheRoomRestartsOnce()
        {
            yield return Load(Level01);
            yield return WaitForTheGate();
            SecurityDrone[] drones = Drones();
            yield return WaitRealUntil(() => drones[0].State == SecurityDrone.DroneState.Pursuing, 8f);
            Assert.AreEqual(SecurityDrone.DroneState.Pursuing, drones[0].State, "The drones find the player and pursue.");
            float gapAtStart = drones[0].Gap;
            float caughtAfter = Time.realtimeSinceStartup;
            yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 12f);
            caughtAfter = Time.realtimeSinceStartup - caughtAfter;
            Assert.IsTrue(FacilityUI.Current.IsReturning, $"Standing still, the drones catch the player. Gap at the start {gapAtStart:F1}, now {drones[0].Gap:F1}.");
            yield return WaitRealUntil(() => FacilityUI.Current.MessageText != null, 3f);
            Assert.AreEqual("CONTAINED", FacilityUI.Current.MessageText, "Being caught reads differently from a fall.");
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning, 8f);
            int catches = 0;
            foreach (SecurityDrone drone in drones)
            {
                catches += drone.Catches;
                Assert.GreaterOrEqual(drone.Gap, 5f, $"After the restart, '{drone.name}' waits behind. Gap {drone.Gap:F1}");
                Assert.AreEqual(SecurityDrone.DroneState.Searching, drone.State, "The chase starts over: the drones look for the player again.");
            }

            Assert.AreEqual(1, catches, "One catch, one restart.");
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            Assert.IsTrue(session.Sections[0].Area.Contains(player.transform.position + Vector3.up), $"Back at the room's start. At {player.transform.position}");
            Assert.Greater(X, FindNamed("First Gate").transform.position.x, "Inside the gate, not outside it.");
            yield return WaitReal(1.5f);
            Assert.IsFalse(FacilityUI.Current.IsReturning, "The restart does not trigger twice.");
            Assert.AreEqual(1f, Time.timeScale, "Normal time.");
            Debug.Log($"[Sector Pursuit] caught {caughtAfter:F1} s after the pursuit began, from a gap of {gapAtStart:F1}.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator SectorPursuit_RunningJumpingAndSliding_OutrunsTheDrones_ToTheShaft_AndOrdinaryJumpsNeverSlowTime()
        {
            yield return Load(Level01);
            yield return WaitForTheGate();
            float tunnel = Marker("Recovery Start").x;
            var gaps = new System.Collections.Generic.List<Vector2>();
            for (float at = X; at < tunnel - 5f;)
            {
                Vector2 gap = GapAfter(at);
                if (gap.x > tunnel - 5f)
                {
                    break;
                }

                gaps.Add(gap);
                at = gap.y + 0.5f;
                if (gaps.Count >= 3)
                {
                    break;
                }
            }

            var hoods = new System.Collections.Generic.List<Bounds>();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r.name.StartsWith("Slide Hood"))
                {
                    hoods.Add(r.bounds);
                }
            }

            Assert.AreEqual(3, gaps.Count, "Three gaps on the way: one in the corridor, two in the passage.");
            Assert.AreEqual(2, hoods.Count, "Two low hoods to slide under.");
            yield return HoldRun();
            float lowest = 1f;
            bool caught = false;
            int nextGap = 0;
            var slid = new bool[hoods.Count];
            float end = Time.realtimeSinceStartup + 50f;
            while (X < tunnel && Time.realtimeSinceStartup < end)
            {
                lowest = Mathf.Min(lowest, Time.timeScale);
                caught |= FacilityUI.Current.IsReturning;
                if (nextGap < gaps.Count && player.IsGrounded && X > gaps[nextGap].x - 1.1f)
                {
                    nextGap++;
                    yield return Tap(keyboard.wKey);
                    continue;
                }

                for (int i = 0; i < hoods.Count; i++)
                {
                    if (!slid[i] && player.IsGrounded && X > hoods[i].min.x - 3f && X < hoods[i].min.x)
                    {
                        slid[i] = true;
                        Press(keyboard.sKey);
                        yield return null;
                        Release(keyboard.sKey);
                    }
                }

                yield return null;
            }

            yield return ReleaseAll();
            Assert.IsFalse(caught, $"Running, jumping and sliding stays ahead of the drones. At {player.transform.position}");
            Assert.GreaterOrEqual(X, tunnel, $"The player reaches the shaft. At {player.transform.position}; gaps jumped {nextGap}");
            Assert.AreEqual(1f, lowest, "Ordinary jumps keep normal time.");
            foreach (SecurityDrone drone in Drones())
            {
                Assert.Greater(drone.Gap, 0f, $"'{drone.name}' is still behind.");
            }
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator SectorPursuit_TheVerticalEscape_FirstContactSlowsTime_TheCameraPushesInAndPullsBack_TheWallJumpPromptBlinks_TwoTransfers_ToThePlatform()
        {
            yield return Load(Level01);
            yield return WaitForTheGate();
            WallRunAscent ascent = Object.FindAnyObjectByType<WallRunAscent>(FindObjectsInactive.Include);
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            CameraWallRunFraming framing = FindNamed("CM Ascent").GetComponent<CameraWallRunFraming>();
            VerticalBackdrop backdrop = Object.FindAnyObjectByType<VerticalBackdrop>(FindObjectsInactive.Include);
            float centre = Marker("Shaft Centre").x;
            TeleportToFeet(Marker("Recovery Start"));
            yield return WaitReal(0.5f);
            foreach (SecurityDrone drone in Drones())
            {
                drone.PlaceBehindPlayer(10f);
            }

            yield return HoldRun();
            yield return WaitRealUntil(() => player.IsWallRunning, 4f);
            Assert.IsTrue(player.IsWallRunning, $"Running into the curved wall becomes a wall run. At {player.transform.position}");
            float contactAt = Time.realtimeSinceStartup;
            yield return WaitRealUntil(() => SlowMotionMoment.AnyActive, 0.5f);
            Assert.IsTrue(SlowMotionMoment.AnyActive, "Time slows right after the first contact.");
            Assert.AreEqual("CM Ascent", ActiveCamera(), "The ascent camera has the climb.");
            float lowest = 1f;
            while (SlowMotionMoment.AnyActive && Time.realtimeSinceStartup - contactAt < 4f)
            {
                lowest = Mathf.Min(lowest, Time.timeScale);
                yield return null;
            }

            float slowSeconds = Time.realtimeSinceStartup - contactAt;
            Assert.That(slowSeconds, Is.InRange(1.2f, 2.1f), "About a second and a half of slow motion.");
            Assert.Less(lowest, 0.5f);
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time comes back.");

            // The camera pushed in at the contact and is now pulling back to show the height (and the drones below).
            float closest = 0f, furthest = 0f;
            bool droneSeen = false;
            while (Time.realtimeSinceStartup - contactAt < 3.5f && guide.CurrentHint != "Wall Jump")
            {
                closest = Mathf.Min(closest, framing.PulseDistance);
                furthest = Mathf.Max(furthest, framing.PulseDistance);
                foreach (SecurityDrone drone in Drones())
                {
                    droneSeen |= drone.IsVisible();
                }

                yield return null;
            }

            Assert.Greater(furthest, 2f, "The camera pulls back to reveal the height.");
            Assert.IsTrue(droneSeen, "The pursuing drones are glimpsed behind and below.");
            Assert.IsTrue(player.IsWallRunning, $"Still on the wall while Run and a direction are held. At {player.transform.position}");

            // The first transfer: the obstruction above, the blinking prompt, slow motion before and during the jump.
            yield return WaitRealUntil(() => guide.CurrentHint == "Wall Jump", 10f);
            Assert.AreEqual("Wall Jump", guide.CurrentHint, $"The wall jump prompt shows at the transfer point. At {player.transform.position}");
            yield return WaitRealUntil(() => guide.CurrentHintText != null && guide.CurrentHintText.Contains("WALL JUMP") && Time.timeScale < 0.6f, 0.8f);
            Assert.AreEqual("[W]  WALL JUMP", guide.CurrentHintText);
            Assert.IsTrue(SlowMotionMoment.AnyActive && Time.timeScale < 0.6f, $"Time is already slow as the obstruction comes up. Time scale {Time.timeScale}");
            yield return WaitReal(0.5f);
            Assert.IsTrue(guide.CurrentHintText != null && guide.CurrentHintText.Contains("WALL JUMP"), "The prompt stays while it is needed.");
            Assert.IsTrue(player.IsWallRunning, "Not attached anywhere else before the jump.");
            yield return Tap(keyboard.wKey);
            Assert.IsTrue(player.IsInWallJump, "W wall jumps.");
            Assert.IsFalse(player.IsWallRunning, "No wall is grabbed before contact.");
            yield return WaitRealUntil(() => player.IsWallRunning, 5f);
            yield return null;
            Assert.IsTrue(player.IsWallRunning && X < centre, $"The opposite wall is caught. At {player.transform.position}");
            Assert.IsTrue(ascent.FirstTransferDone, $"The first transfer is recorded. Transfers {ascent.WallTransfers}, state {ascent.State}, falls {ascent.Falls}");
            Assert.Less(framing.PulseDistance, -0.5f, "The camera is in close after the jump.");
            yield return WaitRealUntil(() => !SlowMotionMoment.AnyActive, 3f);
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time once the transfer is made.");

            // The later transfers: no prompt and no slow motion, each a real jump to the other wall above the obstruction.
            lowest = 1f;
            for (int n = 2; n <= 4; n++)
            {
                GameObject obstruction = FindNamed($"Obstruction {n} (on Wall {(n % 2 == 0 ? "B" : "A")})");
                Assert.NotNull(obstruction, $"The climb has obstruction {n}.");
                float under = obstruction.GetComponent<Renderer>().bounds.min.y;
                yield return WaitRealUntil(() => player.transform.position.y > under - 3.4f || !player.IsWallRunning, 8f);
                Assert.IsTrue(player.IsWallRunning, $"Still climbing before obstruction {n}. At {player.transform.position}");
                bool onB = X < centre;
                yield return Tap(keyboard.wKey);
                float jumpAt = Time.realtimeSinceStartup;
                while (!player.IsWallRunning && Time.realtimeSinceStartup - jumpAt < 3f)
                {
                    lowest = Mathf.Min(lowest, Time.timeScale);
                    yield return null;
                }

                yield return null;
                Assert.IsTrue(player.IsWallRunning && (X < centre) != onB, $"Transfer {n} reaches the other wall. At {player.transform.position}");
                Assert.AreEqual(n, ascent.WallTransfers, $"{n} transfers so far.");
            }

            Assert.AreEqual(1f, lowest, "Later wall jumps keep normal time.");

            // Up and off the top onto the platform, in slow motion from leaving the wall until the landing.
            yield return WaitRealUntil(() => !player.IsWallRunning, 12f);
            Assert.Greater(player.transform.position.y, ascent.ExitY - 2f, $"The run ends at the top of the wall. At {player.transform.position}");
            yield return WaitRealUntil(() => Time.timeScale < 0.6f, 0.6f);
            Assert.IsTrue(SlowMotionMoment.AnyActive && Time.timeScale < 0.6f, $"Slow motion at the end of the wall run. Time scale {Time.timeScale}");
            yield return WaitRealUntil(() => player.IsGrounded, 6f);
            Assert.IsTrue(player.IsGrounded, "Still slowed, the player lands on the platform.");
            yield return WaitRealUntil(() => !SlowMotionMoment.AnyActive, 4f);
            ScriptedRun endpoint = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
            Assert.IsTrue(Mathf.Approximately(Time.timeScale, 1f) || endpoint.Started, $"Normal time after the landing, unless the endpoint's own slow motion has taken over. Time scale {Time.timeScale}");
            yield return WaitRealUntil(() => ascent.State == WallRunAscent.AscentState.Done, 12f);
            yield return ReleaseAll();
            Assert.AreEqual(WallRunAscent.AscentState.Done, ascent.State, $"The player reaches the upper platform. At {player.transform.position}");
            Assert.IsTrue(player.IsGrounded && player.transform.position.y > ascent.ExitY, "Standing on the platform: normal grounded movement.");
            Assert.IsTrue(backdrop.Finished, "The backdrop stops at the platform.");
            Assert.Greater(backdrop.Recycled, 0, "Sections were moved up as the camera climbed.");
            Assert.AreEqual(0, ascent.Falls);
            Assert.GreaterOrEqual(ascent.ExitY, 100f, "A long climb: the platform is over 100 m up.");
            Debug.Log($"[Sector Pursuit] climb: {Time.realtimeSinceStartup - contactAt:F1} s from the first contact to the platform, slow motion {slowSeconds:F2} s, camera pulse {closest:F1} to {furthest:F1}, drone glimpsed {droneSeen}, sections recycled {backdrop.Recycled}.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator SectorPursuit_TheWallRunStart_KeepsTheStride_WithoutRestartingTheStep()
        {
            yield return Load(Level01);
            yield return WaitForTheGate();
            Animator animator = player.GetComponentInChildren<Animator>();
            int[] strides = { Animator.StringToHash("Locomotion"), Animator.StringToHash("WallRun"), Animator.StringToHash("Traverse") };
            foreach (SlowMotionMoment moment in Object.FindObjectsByType<SlowMotionMoment>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                moment.enabled = false;
            }

            TeleportToFeet(Marker("Recovery Start"));
            yield return WaitReal(0.5f);
            yield return HoldRun();
            float centre = Marker("Shaft Centre").x;
            yield return WaitRealUntil(() => X > centre - 2f, 4f);

            // For every hand-over between running states: the stride point the old state had reached when it began, and the
            // point the new state carries on from once the hand-over is under way. In step means the step was not restarted.
            int handOvers = 0;
            float worst = 0f;
            int nextBefore = 0;
            int framesInto = 0;
            float startedAt = 0f;
            float watchUntil = Time.realtimeSinceStartup + 1.6f;
            var trace = new System.Text.StringBuilder();
            while (Time.realtimeSinceStartup < watchUntil)
            {
                int next = 0;
                if (animator.IsInTransition(0))
                {
                    AnimatorStateInfo from = animator.GetCurrentAnimatorStateInfo(0);
                    AnimatorStateInfo to = animator.GetNextAnimatorStateInfo(0);
                    if (System.Array.IndexOf(strides, from.shortNameHash) >= 0 && System.Array.IndexOf(strides, to.shortNameHash) >= 0 && from.shortNameHash != to.shortNameHash)
                    {
                        next = to.shortNameHash;
                        framesInto = next == nextBefore ? framesInto + 1 : 0;
                        if (framesInto == 0)
                        {
                            startedAt = from.normalizedTime - Mathf.Floor(from.normalizedTime);
                        }
                        else if (framesInto == 2)
                        {
                            float carried = to.normalizedTime - Mathf.Floor(to.normalizedTime);
                            float d = Mathf.Abs(carried - startedAt);
                            d = Mathf.Min(d, 1f - d);
                            handOvers++;
                            worst = Mathf.Max(worst, d);
                            trace.Append($"{startedAt:F2}->{carried:F2} ");
                        }
                    }
                }

                nextBefore = next;
                yield return null;
            }

            yield return ReleaseAll();
            Assert.IsTrue(player.IsWallRunning || player.transform.position.y > 4f, $"The run became a wall run. At {player.transform.position}");
            Assert.GreaterOrEqual(handOvers, 1, "The run hands over from the ground to the wall.");
            Assert.Less(worst, 0.12f, $"Every hand-over keeps the stride in step ({handOvers} hand-overs, worst {worst:F2} of a cycle apart): {trace}");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator SectorPursuit_AFallInTheShaft_PutsThePlayerBack_FreezesWithTheHoldPrompt_UntilRunAndRightAreHeld()
        {
            yield return Load(Level01);
            yield return WaitForTheGate();
            WallRunAscent ascent = Object.FindAnyObjectByType<WallRunAscent>(FindObjectsInactive.Include);
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            TeleportToFeet(Marker("Recovery Start"));
            yield return WaitReal(0.5f);
            foreach (SecurityDrone drone in Drones())
            {
                drone.PlaceBehindPlayer(12f);
            }

            yield return HoldRun();
            yield return WaitRealUntil(() => player.IsWallRunning, 4f);
            yield return WaitRealUntil(() => !SlowMotionMoment.AnyActive, 4f);
            yield return WaitReal(0.3f);
            Assert.IsTrue(player.IsWallRunning, "Climbing.");
            Release(keyboard.leftShiftKey);
            yield return WaitRealUntil(() => ascent.State == WallRunAscent.AscentState.Frozen, 10f);
            Assert.AreEqual(WallRunAscent.AscentState.Frozen, ascent.State, $"Letting go and falling starts the recovery. At {player.transform.position}");
            Assert.AreEqual(1, ascent.Falls);
            Assert.AreEqual(0f, Time.timeScale, "The game waits, frozen.");
            Assert.AreEqual(ascent.RecoveryHold.position.x, X, 0.3f, "Back at the start of the climb, just before the first wall.");
            yield return WaitRealUntil(() => guide.CurrentHintText != null && guide.CurrentHintText.StartsWith("KEEP HOLDING"), 2f);
            Assert.AreEqual("KEEP HOLDING  LEFT SHIFT + D  TO RUN ON THE WALL", guide.CurrentHintText, "The prompt names the real keys, in capitals, and the wall's direction.");
            Vector3 frozenAt = player.transform.position;
            yield return WaitReal(1f);
            Assert.AreEqual(0f, Vector3.Distance(frozenAt, player.transform.position), 0.001f, "Nothing falls while waiting.");

            // A pause and a resume leave it frozen.
            FacilityUI.Current.OpenPause();
            yield return WaitReal(0.3f);
            FacilityUI.Current.Resume();
            yield return WaitReal(0.3f);
            Assert.AreEqual(0f, Time.timeScale, "Still frozen after a pause.");
            Assert.AreEqual(WallRunAscent.AscentState.Frozen, ascent.State, "Only Run plus the direction resume it (D alone is held).");

            Press(keyboard.leftShiftKey);
            yield return WaitRealUntil(() => ascent.State != WallRunAscent.AscentState.Frozen, 2f);
            Assert.AreEqual(1f, Time.timeScale, "Holding Run and D resumes at normal speed.");
            yield return WaitRealUntil(() => player.IsWallRunning, 3f);
            Assert.IsTrue(player.IsWallRunning, $"The climb starts again on real contact. At {player.transform.position}");
            yield return ReleaseAll();
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator SectorPursuit_TheEndpoint_TakesControl_TheCameraStops_TheDronesFollowUp_CutsToBlack_ThenTheObservationSection()
        {
            GameProgress.Clear();
            yield return Load(Level01);
            yield return WaitForTheGate();
            ScriptedRun end = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
            Assert.AreEqual(Level03, end.NextScene);
            Assert.AreEqual("ACCESSING SECTOR", end.LoadingMessage);
            Vector3 platform = Marker("Upper Platform Level");
            SecurityDrone[] drones = Drones();
            yield return WaitRealUntil(() => drones[1].State != SecurityDrone.DroneState.Dormant, 3f);
            TeleportToFeet(platform + new Vector3(3f, 0f, 0f));

            // A teleport 100 m up leaves the cameras catching up; in play they have followed the climb all along.
            yield return WaitReal(3f);

            Press(keyboard.dKey);
            yield return WaitRealUntil(() => end.Started, 5f);
            Release(keyboard.dKey);
            Assert.IsTrue(end.Started, "Reaching the trigger starts the endpoint.");
            Assert.IsTrue(FacilityUI.Current.IsCutscene && !player.enabled, "Control is taken.");
            float takenAt = Time.realtimeSinceStartup;
            foreach (SecurityDrone drone in drones)
            {
                Assert.AreEqual(SecurityDrone.DroneState.Holding, drone.State, "The drones wait below.");
                Camera seen = Camera.main;
                Assert.IsFalse(drone.IsVisible(), $"They are out of the frame for now. '{drone.name}' at {drone.transform.position} (route {drone.RouteDistance:F1}, gap {drone.Gap:F1}); camera at {seen.transform.position}, view {seen.ViewportToWorldPoint(new Vector3(0f, 0f, 41f))} to {seen.ViewportToWorldPoint(new Vector3(1f, 1f, 41f))}; player at {player.transform.position}");
            }

            // A slow-motion beat before the camera lets go, then normal time as it slows to a stop.
            yield return WaitRealUntil(() => Time.timeScale < 0.6f, 0.6f);
            Assert.Less(Time.timeScale, 0.6f, "Slow motion as control is taken.");
            Assert.AreEqual("CM Ascent", ActiveCamera(), "The camera still follows during the slow motion.");
            yield return WaitRealUntil(() => end.Stage == "Camera Stopping", 10f);
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time again before the camera stops.");
            Assert.Greater(Time.realtimeSinceStartup - takenAt, end.SlowTotalSeconds, "The camera only lets go after the slow motion.");
            yield return WaitRealUntil(() => end.Stage == "Empty Corridor", 15f);
            Assert.AreEqual("CM Endpoint (still)", ActiveCamera(), "The camera has stopped on the platform.");
            Camera view = Camera.main;
            float emptyAt = Time.realtimeSinceStartup;
            Assert.Greater(view.WorldToViewportPoint(player.transform.position).x, 1f, $"The protagonist has run out of view. Player {player.transform.position}, camera {view.transform.position}, active {ActiveCamera()}, still at {FindNamed("CM Endpoint (still)").transform.position}, time scale {Time.timeScale}");
            Vector3 cameraAt = view.transform.position;
            bool dronesSeen = false;
            float seenAfter = float.MaxValue;
            float holdEnd = Time.realtimeSinceStartup + end.EmptySeconds - 0.2f;
            while (Time.realtimeSinceStartup < holdEnd)
            {
                foreach (SecurityDrone drone in drones)
                {
                    if (!dronesSeen && drone.State == SecurityDrone.DroneState.Exiting && drone.IsVisible())
                    {
                        dronesSeen = true;
                        seenAfter = Time.realtimeSinceStartup - emptyAt;
                    }
                }

                yield return null;
            }

            string where = "";
            foreach (SecurityDrone drone in drones)
            {
                where += $"{drone.name} {drone.State} at {drone.transform.position} (route {drone.RouteDistance:F1}); ";
            }

            Assert.IsTrue(dronesSeen, $"The drones come up into the still view after the protagonist. {where}camera at {view.transform.position}, view {view.ViewportToWorldPoint(new Vector3(0f, 0f, 41f))} to {view.ViewportToWorldPoint(new Vector3(1f, 1f, 41f))}");
            Assert.Less(seenAfter, 2.5f, "The drones arrive soon after the protagonist has gone.");
            Assert.AreEqual(0f, Vector3.Distance(cameraAt, view.transform.position), 0.01f, "The camera holds.");
            yield return WaitRealUntil(() => end.Stage == "Black", 4f);
            Assert.Greater(FacilityUI.Current.Darkness, 0.99f, "Cut to black.");
            Assert.Less(Time.realtimeSinceStartup - takenAt, 9f, "The whole endpoint is short (it was 13 s to the black).");
            yield return WaitRealUntil(() => FacilityUI.Current.LoadingVisible, 3f);
            Assert.AreEqual("ACCESSING SECTOR", FacilityUI.Current.LoadingMessage);
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level03, 15f);
            yield return WaitRealUntil(() => FacilityUI.Current != null && !FacilityUI.Current.LoadingVisible, 6f);
            Assert.AreEqual(Level03, SceneManager.GetActiveScene().name, "The next scene loads once.");
            Gather();
            yield return WaitReal(0.3f);
            Assert.AreEqual(1f, Time.timeScale, "Normal time.");
            foreach (SecurityDrone drone in Object.FindObjectsByType<SecurityDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.AreEqual(SecurityDrone.DroneState.Dormant, drone.State, "Nothing from the chase is left: the next scene's drones wait in their hatches.");
            }

            // The Observation Section opens on the protagonist walking in, as a cutscene, then hands control back.
            WalkIn walkIn = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            Assert.NotNull(walkIn, "The next level opens on the walk in.");
            Assert.IsTrue(walkIn.Played && FacilityUI.Current.IsCutscene && GameplayHold.Active, $"Held while they walk in. Stage {walkIn.Stage}");
            Assert.AreEqual("CM Walk In (held)", ActiveCamera(), "The held camera frames the way in.");
            Assert.Less(X, walkIn.StopAt.position.x - 2f, $"Still on the way in. At {player.transform.position}");
            yield return WaitForTheWalkIn();
            Assert.AreEqual(walkIn.StopAt.position.x, X, 0.1f, "They stop where control comes back.");
            Assert.IsFalse(GameplayHold.Active || FacilityUI.Current.IsCutscene, "Control is back in the next level.");
            Assert.IsTrue(player.enabled);
            Assert.AreEqual(Level03, GameProgress.Scene);
        }

        //==================== THE OPENING (L00) =====================
        [UnityTest, Timeout(150000)]
        public IEnumerator Opening_TheTransportAndTheAwakening_PlayWithoutControl_ThenHandOverWalkingOnly()
        {
            yield return Load(Level00);
            OpeningSequence opening = Object.FindAnyObjectByType<OpeningSequence>(FindObjectsInactive.Include);
            OpeningControls controls = Object.FindAnyObjectByType<OpeningControls>(FindObjectsInactive.Include);
            FacilityUI ui = FacilityUI.Current;
            Assert.IsFalse(opening.Skipped, "A new game plays the opening.");
            Assert.IsTrue(ui.IsCutscene, "No control during the transport.");
            Assert.Greater(ui.Darkness, 0.9f, "The game begins almost completely black.");
            Assert.IsFalse(player.MoveAction.enabled || player.JumpAction.enabled || player.RunAction.enabled || player.SlideAction.enabled, "Every key is held back.");
            Assert.AreEqual("CM Transport (side-on)", ActiveCamera(), "The side-on transport camera.");

            // The chambers travel at one steady speed, and the camera travels with them.
            Transform carriage = FindNamed("Carriage").transform;
            Camera view = Camera.main;
            yield return WaitRealUntil(() => opening.Stage == "Transport", 6f);
            float x0 = carriage.position.x, c0 = view.transform.position.x, t0 = Time.realtimeSinceStartup;
            yield return WaitReal(2f);
            float x1 = carriage.position.x, c1 = view.transform.position.x, t1 = Time.realtimeSinceStartup;
            yield return WaitReal(2f);
            float x2 = carriage.position.x, t2 = Time.realtimeSinceStartup;
            float speedA = (x1 - x0) / (t1 - t0), speedB = (x2 - x1) / (t2 - t1);
            Assert.AreEqual(1.6f, speedA, 0.15f, "The transport speed.");
            Assert.AreEqual(speedA, speedB, 0.15f, "The transport keeps a constant speed.");
            Assert.Greater(c1 - c0, 2f, "The camera follows the transport.");
            Assert.Less(ui.Darkness, 0.8f, "The silhouettes slowly become visible.");

            // The protagonist's chamber is lit for a moment.
            Light moment = FindNamed("Protagonist Light").GetComponent<Light>();
            float brightest = 0f;
            yield return WaitRealUntil(() => opening.Stage == "Protagonist", 12f);
            float until = Time.realtimeSinceStartup + 4.4f;
            while (Time.realtimeSinceStartup < until)
            {
                brightest = Mathf.Max(brightest, moment.intensity);
                yield return null;
            }

            Assert.Greater(brightest, 4f, "The protagonist's chamber becomes visible.");
            Assert.Less(moment.intensity, brightest * 0.5f, "Only briefly.");

            // Black, an impact, silence, the crash; glass falls; the transport is gone.
            yield return WaitRealUntil(() => opening.Stage == "Impact", 10f);
            Assert.Greater(ui.Darkness, 0.99f, "The impact is heard in complete black.");
            yield return null;
            AudioSource creak = FindNamed("Glass Creaking (slot)").GetComponent<AudioSource>();
            Assert.IsTrue(creak.clip != null && creak.isPlaying, "The glass creaks after the impact.");
            yield return WaitRealUntil(() => opening.Stage == "Crash", 3f);
            yield return null;
            AudioSource smash = FindNamed("Glass Breaking (slot)").GetComponent<AudioSource>();
            Assert.IsTrue(smash.clip != null && smash.isPlaying, "Then it smashes.");
            Assert.IsFalse(FindNamed("Glass Shards").GetComponentInChildren<Rigidbody>().isKinematic, "The shards fall at the crash.");
            Assert.IsNull(GameObject.Find("Carriage"), "The transport is switched off once it has gone.");

            // The awakening: the emergency strip comes up on the chamber, seen from low down, and the keys still do nothing.
            yield return WaitRealUntil(() => opening.Stage == "Emergency Light", 5f);
            Assert.AreEqual("CM Chamber (low)", ActiveCamera(), "The low camera on the damaged chamber.");
            Assert.IsFalse(smash.isPlaying, "Only the first smash of the recording is heard.");

            // The protagonist is already lying in the broken chamber as the light comes up, so nothing pops into view later.
            Animator body = player.GetComponentInChildren<Animator>();
            Assert.IsTrue(player.GetComponentInChildren<SkinnedMeshRenderer>().enabled, "The protagonist is in the chamber as the light comes up.");
            Assert.IsTrue(body.GetCurrentAnimatorStateInfo(0).IsName("Crawl") && body.speed == 0f, "Still, in the first pose of the crawl, not standing.");
            Assert.AreEqual(FindNamed("Crawl Start").transform.position.x, X, 0.05f, "In the chamber.");
            float lyingY = player.transform.position.y;
            float startX = X;
            Press(keyboard.dKey);
            yield return WaitReal(1f);
            Release(keyboard.dKey);
            Assert.AreEqual(startX, X, 0.01f, "No control before the awakening ends.");
            // The crawl out of the broken tank and the getting up now play on screen (Mixamo Crawling and Standing).
            Assert.IsTrue(opening.HasCrawlAnimation, "The Protagonist has the Crawl and GetUp states.");
            yield return WaitRealUntil(() => opening.Stage == "Crawl", 12f);
            Assert.AreEqual("Crawl", opening.Stage, "The protagonist crawls out, seen.");
            yield return WaitReal(0.3f);
            Assert.IsTrue(body.GetCurrentAnimatorStateInfo(0).IsName("Crawl") && body.speed == 1f, "The crawl clip plays from that pose.");
            Assert.AreEqual(lyingY, player.transform.position.y, 0.01f, "The body does not rise as the crawl starts.");
            yield return WaitRealUntil(() => opening.Stage == "Getting Up", 30f);
            Assert.AreEqual("Getting Up", opening.Stage, $"Then gets up. At {player.transform.position}");

            // Getting up plays to its end (it was cut two thirds of the way up, and the rest slid the body with no step).
            float risen = 0f;
            float upUntil = Time.realtimeSinceStartup + 6f;
            while (opening.Stage == "Getting Up" && Time.realtimeSinceStartup < upUntil)
            {
                AnimatorStateInfo rising = body.GetCurrentAnimatorStateInfo(0);
                if (rising.IsName("GetUp"))
                {
                    risen = Mathf.Max(risen, rising.normalizedTime);
                }

                yield return null;
            }

            Assert.Greater(risen, 0.85f, "Getting up plays to its end before standing.");

            // Standing, before the hand-over: the keys still move nothing.
            Assert.AreEqual("Standing", opening.Stage);
            float standX = X;
            Press(keyboard.dKey);
            yield return WaitReal(0.8f);
            Release(keyboard.dKey);
            Assert.IsFalse(opening.Finished, "Still in the cutscene.");
            Assert.AreEqual(standX, X, 0.01f, "No movement until the cutscene is done.");
            yield return WaitRealUntil(() => opening.Finished, 12f);
            Assert.IsTrue(opening.Finished, $"The awakening ends. Stage {opening.Stage}");
            foreach (Rigidbody shard in FindNamed("Glass Shards").GetComponentsInChildren<Rigidbody>())
            {
                Assert.IsTrue(shard.isKinematic, "The shards have settled and no longer block anything.");
            }

            // Control: walking only, and the move prompt from the real bindings.
            Assert.IsFalse(ui.IsCutscene);
            Assert.IsTrue(controls.IsAllowed(OpeningControls.Ability.Move));
            Assert.IsFalse(controls.IsAllowed(OpeningControls.Ability.Run) || controls.IsAllowed(OpeningControls.Ability.Slide) || controls.IsAllowed(OpeningControls.Ability.Jump), "Only walking so far.");
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            yield return WaitRealUntil(() => guide.CurrentHintText != null, 2f);
            Assert.AreEqual("Move", guide.CurrentHint);
            StringAssert.Contains("A / D", guide.CurrentHintText);
            StringAssert.Contains("MOVE", guide.CurrentHintText);
            yield return WaitRealUntil(() => ActiveCamera() == "CM Follow Camera", 3f);
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), "Back to the gameplay camera.");

            startX = X;
            Press(keyboard.dKey);
            yield return null;
            Press(keyboard.leftShiftKey);
            yield return WaitReal(1.2f);
            Assert.IsFalse(player.IsRunning, "Running is not handed over yet.");
            yield return ReleaseAll();
            Assert.Greater(X - startX, 3f, $"The player walks. {Describe()}");
            yield return WaitReal(0.6f);
            Assert.AreNotEqual("Move", guide.CurrentHint, "The move prompt goes once movement is registered.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Opening_FirstMovement_TeachesRunThenSlide_ThenJump_EachPromptGoneOnceDone()
        {
            yield return LoadOpeningPastTheAwakening();
            OpeningControls controls = Object.FindAnyObjectByType<OpeningControls>(FindObjectsInactive.Include);
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            Transform runFrom = FindNamed("Run From").transform;
            Transform low = FindNamed("Low Opening").transform;

            // Running comes with the longer service passage.
            yield return WalkTo(runFrom.position.x + 0.5f);
            Assert.IsTrue(controls.IsAllowed(OpeningControls.Ability.Run));
            yield return WaitRealUntil(() => guide.CurrentHint == "Run" && guide.CurrentHintText != null, 2f);
            StringAssert.Contains("Left Shift", guide.CurrentHintText);
            StringAssert.Contains("RUN", guide.CurrentHintText);
            yield return HoldRun();
            yield return WaitReal(1f);
            Assert.IsTrue(player.IsRunning, $"The player runs. {Describe()}");

            // The low opening: the slide prompt comes up on the approach, and the opening stops anyone who does not slide.
            yield return WaitRealUntil(() => guide.CurrentHint == "Slide", 5f);
            Assert.AreEqual("Slide", guide.CurrentHint, "The run prompt has gone; the slide prompt is up.");
            StringAssert.Contains("S", guide.CurrentHintText);
            StringAssert.Contains("SLIDE WHILE RUNNING", guide.CurrentHintText);
            Assert.IsTrue(controls.IsAllowed(OpeningControls.Ability.Slide));
            yield return WaitRealUntil(() => X >= low.position.x + 1f, 4f);
            yield return WaitReal(0.5f);
            Assert.Less(X, low.position.x + 0.5f, "The low opening cannot be walked through.");

            // Back up, run at it and slide.
            yield return ReleaseAll();
            Teleport(new Vector3(low.position.x - 9f, 1f, 0f));
            yield return WaitReal(0.3f);
            yield return HoldRun();
            yield return WaitRealUntil(() => X >= low.position.x - 3f, 3f);
            yield return Tap(keyboard.sKey);
            yield return WaitRealUntil(() => player.IsSliding, 1f);
            Assert.IsTrue(player.IsSliding, $"The slide works with the existing controller. {Describe()}");
            yield return WaitRealUntil(() => X > low.position.x + 7f, 4f);
            Assert.Greater(X, low.position.x + 6f, $"The slide carries the player under the opening. {Describe()}");
            Assert.AreNotEqual("Slide", guide.CurrentHint, "The slide prompt goes once the slide is done.");

            // Jumping comes with the first gap.
            Transform jumpFrom = FindNamed("Jump From").transform;
            Assert.IsFalse(controls.IsAllowed(OpeningControls.Ability.Jump), "No jump before the first gap.");
            yield return WaitRealUntil(() => X >= jumpFrom.position.x + 0.5f, 10f);
            yield return ReleaseAll();
            Assert.IsTrue(controls.IsAllowed(OpeningControls.Ability.Jump));
            yield return WaitRealUntil(() => guide.CurrentHint == "Jump", 2f);
            StringAssert.Contains("W", guide.CurrentHintText);
            StringAssert.Contains("JUMP", guide.CurrentHintText);
            yield return Tap(keyboard.wKey);
            yield return WaitReal(0.6f);
            Assert.AreNotEqual("Jump", guide.CurrentHint, "The jump prompt goes once the player jumps.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Opening_TheFirstGapTakesAJump_TheSecondARunningJump()
        {
            yield return LoadOpeningPastTheAwakening();
            Vector2 first = GapAfter(FindNamed("Jump From").transform.position.x);
            Vector2 second = GapAfter(first.y + 1f);
            bool made = false;
            yield return JumpGap(first, false, ok => made = ok);
            Assert.IsTrue(made, $"A walking jump clears the first gap ({first.y - first.x:0.0} m). {Describe()}");
            yield return WaitReal(2.5f);
            yield return JumpGap(second, false, ok => made = ok);
            Assert.IsFalse(made, $"A walking jump does not clear the second gap ({second.y - second.x:0.0} m). At {player.transform.position}");
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning, 5f);
            yield return WaitReal(0.5f);
            yield return JumpGap(second, true, ok => made = ok);
            Assert.IsTrue(made, $"A running jump clears the second gap ({second.y - second.x:0.0} m). {Describe()}");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Opening_TheRun_TakesControl_TheCameraStops_CutsToBlack_ThenTheFirstGateClosesBehind()
        {
            GameProgress.Clear();
            yield return LoadOpeningPastTheAwakening();
            ScriptedRun run = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
            Teleport(new Vector3(run.transform.position.x - 6f, 1f, 0f));
            yield return WaitReal(0.4f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => run.Started, 4f);
            Release(keyboard.dKey);
            Assert.IsTrue(run.Started, "Crossing the trigger starts the run.");
            Assert.IsTrue(FacilityUI.Current.IsCutscene && !player.enabled, "Control is taken.");

            // Pressing back does nothing: the protagonist keeps running on.
            float before = X;
            Press(keyboard.aKey);
            yield return WaitReal(0.8f);
            Release(keyboard.aKey);
            Assert.Greater(X - before, 4f, "The protagonist runs by themselves.");
            Assert.AreEqual("CM Run (follow)", ActiveCamera(), "The run camera follows.");

            // The camera stops and the protagonist runs out of the frame.
            yield return WaitRealUntil(() => run.Stage == "Empty Corridor", 15f);
            Assert.AreEqual("CM Run (still)", ActiveCamera(), "The camera has stopped.");
            Camera view = Camera.main;
            Assert.Greater(view.WorldToViewportPoint(player.transform.position).x, 1.05f, "The protagonist is out of view.");
            Vector3 cameraAt = view.transform.position;
            yield return WaitReal(1f);
            Assert.AreEqual(0f, Vector3.Distance(cameraAt, view.transform.position), 0.01f, "The camera holds on the empty corridor.");
            yield return WaitRealUntil(() => run.Stage == "Black", 4f);
            Assert.Greater(FacilityUI.Current.Darkness, 0.99f, "Cut to black.");

            // The next scene: the First Gate.
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level01, 15f);
            Assert.AreEqual(Level01, SceneManager.GetActiveScene().name);
            yield return null;
            Gather();
            FirstGateSequence gate = Object.FindAnyObjectByType<FirstGateSequence>(FindObjectsInactive.Include);
            AccessDoor door = FindNamed("First Gate").GetComponent<AccessDoor>();
            Transform threshold = FindNamed("Threshold").transform;
            Assert.AreEqual("CM First Gate", ActiveCamera(), "The scene opens on the gate.");
            Assert.AreEqual(AccessDoor.DoorState.Open, door.State, "The gate is open as the protagonist comes in.");
            Assert.Less(X, threshold.position.x, "The protagonist starts outside the gate.");
            yield return WaitRealUntil(() => door.State != AccessDoor.DoorState.Open, 8f);
            Assert.GreaterOrEqual(gate.ClosedFromX, threshold.position.x, "The gate only closes once the protagonist is through.");
            yield return WaitRealUntil(() => gate.Stage == "Shut", 8f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The gate shuts completely.");
            Assert.IsTrue(door.IsLocked, "It stays shut.");
            Assert.AreEqual("CM First Gate", ActiveCamera(), "The camera holds on the shut gate.");
            yield return WaitRealUntil(() => gate.Stage == "Intercom", 5f);
            Assert.AreEqual("Intercom", gate.Stage, "The intercom placeholder has its moment.");
            yield return WaitRealUntil(() => gate.Finished, 10f);
            yield return WaitRealUntil(() => ActiveCamera() == "CM Follow Camera", 4f);
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), "Back to the gameplay camera.");
            Assert.IsTrue(player.enabled && !FacilityUI.Current.IsCutscene && !GameplayHold.Active, "Control is back.");
            float atStop = X;
            yield return WalkTo(atStop + 2f);
            Assert.Greater(X, atStop + 1.5f, $"Normal play resumes. {Describe()}");
            Assert.Greater(Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include).Sections[0].transform.Find("Entry Point").position.x, door.transform.position.x, "A restart now puts the player inside the gate.");
            Assert.AreEqual(Level01, GameProgress.Scene);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Opening_RoomsBehindSwitchOff_ComeBackOnReturn_AndNeverFlickerAtABoundary()
        {
            yield return LoadOpeningPastTheAwakening();
            RoomActivation activation = Object.FindAnyObjectByType<RoomActivation>(FindObjectsInactive.Include);
            GameObject chamber = activation.Rooms[0], corridor = activation.Rooms[1];
            // Every renderer of the level, on or off: rooms ahead are already off at the start now.
            int renderersBefore = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

            // Past the middle of the service passage, the chamber and the corridor are behind the camera and switched off.
            Bounds passage = activation.BoundsOf(2);
            Teleport(new Vector3(passage.center.x + 2f, 1f, 0f));
            yield return WaitReal(2f);
            Assert.IsFalse(chamber.activeSelf || corridor.activeSelf, "Rooms left behind are switched off.");
            Assert.IsTrue(activation.Rooms[2].activeSelf && activation.Rooms[3].activeSelf, "The room in play and the one ahead stay on.");
            Assert.Less(Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length, renderersBefore - 40, "Fewer active renderers.");
            Assert.IsTrue(player.IsGrounded, "The player stands on the room in play.");

            // Walking back (from this side of the low opening): the corridor is switched on again before the player reaches it.
            Bounds corridorBounds = activation.BoundsOf(1);
            Teleport(new Vector3(passage.min.x + 10f, 1f, 0f));
            yield return null;
            Assert.IsFalse(corridor.activeSelf, "Still off while the player is well into the passage.");
            Press(keyboard.aKey);
            yield return WaitRealUntil(() => corridor.activeSelf, 6f);
            Assert.IsTrue(corridor.activeSelf, "Coming back switches the room on again.");
            Assert.Greater(X, corridorBounds.max.x, "It is on before the player gets there.");
            yield return WaitRealUntil(() => X < corridorBounds.center.x, 8f);
            Release(keyboard.aKey);
            Assert.IsTrue(chamber.activeSelf, "Back in the corridor, the chamber behind is on again.");
            Assert.IsTrue(player.IsGrounded, "No missing floor on the way back.");

            // Put straight back into the chamber: it is there the same frame.
            Teleport(new Vector3(passage.center.x + 2f, 1f, 0f));
            yield return WaitReal(2f);
            Assert.IsFalse(chamber.activeSelf);
            Teleport(FindNamed("Stand Point").transform.position + new Vector3(-3f, 1f, 0f));
            yield return null;
            Assert.IsTrue(chamber.activeSelf, "A room the player is put into is switched on at once.");
            yield return WaitReal(0.5f);
            Assert.IsTrue(player.IsGrounded && player.transform.position.y > 0.5f, $"The player never falls through. At {player.transform.position}");

            // Moving back and forth over a boundary does not switch a room on and off over and over.
            Teleport(new Vector3(corridorBounds.center.x - 1f, 1f, 0f));
            yield return WaitReal(1f);
            int switches = activation.Switches;
            for (int i = 0; i < 4; i++)
            {
                Teleport(new Vector3(corridorBounds.center.x + 1.5f, 1f, 0f));
                yield return WaitReal(0.4f);
                Teleport(new Vector3(corridorBounds.center.x - 1.5f, 1f, 0f));
                yield return WaitReal(0.4f);
            }

            Assert.LessOrEqual(activation.Switches - switches, 1, "No repeated switching at a boundary.");
        }

        //==================== LEVEL 5 =====================
        [UnityTest]
        public IEnumerator Level05_OrdinaryJumpsNeverSlowTime()
        {
            yield return Load(Level05);
            SlowMotionMoment moment = Object.FindAnyObjectByType<SlowMotionMoment>(FindObjectsInactive.Include);
            float startX = X;
            yield return HoldRun();
            yield return WaitReal(0.6f);
            float lowest = 1f;
            for (int jump = 0; jump < 3; jump++)
            {
                yield return Tap(keyboard.wKey);
                float end = Time.realtimeSinceStartup + 0.8f;
                while (Time.realtimeSinceStartup < end)
                {
                    lowest = Mathf.Min(lowest, Time.timeScale);
                    yield return null;
                }
            }

            float travelled = X - startX;
            yield return ReleaseAll();
            Assert.Greater(travelled, 8f, "The player really ran and jumped.");
            Assert.AreEqual(1f, lowest, "Jumps away from the authored ledge keep normal time.");
            Assert.AreEqual(0, moment.Attempts, "None of them counted as the authored jump.");
        }

        [UnityTest]
        public IEnumerator Level05_SlowMotionOnTheDropIntoTheShaft_FirstTryThenEveryOther_AndTimeAlwaysComesBack()
        {
            yield return Load(Level05);
            SlowMotionMoment moment = Object.FindAnyObjectByType<SlowMotionMoment>(FindObjectsInactive.Include);
            Bounds zone = moment.GetComponent<BoxCollider>().bounds;
            float startX = zone.min.x - 7f;
            float floor = FloorBelow(startX, zone.max.y + 5f);
            Assert.IsFalse(float.IsNaN(floor), "There is a ledge to run along before the drop.");

            // First try: slow motion while in the air, then normal time again.
            Teleport(new Vector3(startX, floor + 1.1f, 0f));
            yield return WaitReal(0.3f);
            yield return HoldRun();
            yield return WaitRealUntil(() => SlowMotionMoment.AnyActive, 4f);
            Assert.IsTrue(SlowMotionMoment.AnyActive, $"Running off the ledge starts the moment. At {player.transform.position}; {Describe()}");
            yield return WaitReal(0.35f);
            yield return ReleaseAll();
            Assert.Less(Time.timeScale, 0.6f, "Time slows while airborne.");
            Assert.Less(Time.fixedDeltaTime, 0.015f, "Physics steps scale with it, so moving objects stay smooth.");
            yield return WaitRealUntil(() => !SlowMotionMoment.AnyActive, 6f);
            Assert.IsFalse(SlowMotionMoment.AnyActive, "The moment ends by itself.");
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time comes back.");
            Assert.AreEqual(0.02f, Time.fixedDeltaTime, 0.0001f, "The physics step comes back.");
            Assert.AreEqual(1, moment.Plays);

            // Second try: normal speed, so retries stay quick.
            Teleport(new Vector3(startX, floor + 1.1f, 0f));
            yield return WaitReal(0.3f);
            yield return HoldRun();
            float lowest = 1f;
            float end = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < end)
            {
                lowest = Mathf.Min(lowest, Time.timeScale);
                yield return null;
            }

            yield return ReleaseAll();
            Assert.AreEqual(2, moment.Attempts, "The second run off the ledge counts as an attempt.");
            Assert.AreEqual(1f, lowest, "The second attempt keeps normal time.");
        }

        [UnityTest]
        public IEnumerator Level05_CatchingTheFragment_LeadsToTheCore_WithWhoWasI()
        {
            yield return Load(Level05);
            LevelExit exit = Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include);
            Assert.AreEqual(Level06, exit.NextScene);
            Teleport(exit.transform.position - Vector3.up * 0.5f);
            yield return WaitRealUntil(() => exit.Used, 4f);
            Assert.IsTrue(exit.Used, "The exit fires after its pause.");
            yield return WaitRealUntil(() => FacilityUI.Current.LoadingVisible, 1f);
            Assert.AreEqual("WHO WAS I?", FacilityUI.Current.LoadingMessage);
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level06, 15f);
            yield return WaitRealUntil(() => FacilityUI.Current != null && !FacilityUI.Current.LoadingVisible, 6f);
            Assert.AreEqual(Level06, SceneManager.GetActiveScene().name);
            Assert.IsFalse(GameplayHold.Active);
        }

        //==================== EVERY LEVEL =====================
        [UnityTest]
        public IEnumerator EveryLevel_HasTheInterface_ACheckpointPerRoom_AndAnExitToTheNextInOrder()
        {
            for (int i = 0; i < Chain.Length; i++)
            {
                var link = Chain[i];
                yield return Load(link.scene);
                Assert.NotNull(FacilityUI.Current, $"{link.scene} has the Facility UI.");
                Assert.GreaterOrEqual(FacilityUI.Current.LevelIndexOf(link.scene), 1, $"{link.scene} is in the level order, after the opening.");
                yield return WaitForTheGate();
                yield return WaitForTheLanding();
                PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
                GeneratedRoom[] rooms = Object.FindObjectsByType<GeneratedRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Assert.GreaterOrEqual(session.Sections.Count, 3, $"{link.scene} has a checkpoint per room.");
                Assert.IsTrue(session.Sections[0].Area.Contains(player.transform.position + Vector3.up), $"{link.scene} starts in its first room. At {player.transform.position}");
                Assert.IsTrue(player.IsGrounded && !player.ControlLocked, $"{link.scene} opens standing, with control.");
                LevelExit exit = Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include);
                HoleJump hole = Object.FindAnyObjectByType<HoleJump>(FindObjectsInactive.Include);
                if (exit == null && hole != null)
                {
                    // The Observation Section ends in the jump down the hole, which loads the next level itself.
                    Assert.AreEqual(link.next, hole.NextScene, $"{link.scene} leads to the next level.");
                    Assert.AreEqual(link.message, hole.LoadingMessage, $"The loading line after {link.scene}.");
                    Assert.IsFalse(link.bright);
                }
                else if (exit == null)
                {
                    // Sector Pursuit ends in its endpoint cutscene, which loads the next level itself.
                    ScriptedRun endpoint = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
                    Assert.NotNull(endpoint, $"{link.scene} has a way out.");
                    Assert.AreEqual(link.next, endpoint.NextScene, $"{link.scene} leads to the next level.");
                    Assert.AreEqual(link.message, endpoint.LoadingMessage, $"The loading line after {link.scene}.");
                    Assert.IsFalse(link.bright);
                }
                else
                {
                    Assert.AreEqual(link.next, exit.NextScene, $"{link.scene} leads to the next level.");
                    Assert.AreEqual(link.message, exit.LoadingMessage, $"The loading line after {link.scene}.");
                    Assert.AreEqual(link.bright, exit.BrightTransition, $"{link.scene}: only the step out into daylight is pale.");
                }
                Assert.Greater(rooms.Length, 2, $"{link.scene} is built from generated rooms.");
            }
        }

        //==================== LEVEL 2 =====================
        [UnityTest]
        public IEnumerator Level02_TheTestRigIsPassedBySwappingThroughTheGlass()
        {
            yield return Load(Level02);
            Swappable housing = FindNamed("Swap Housing (test rig)").GetComponent<Swappable>();
            float glassX = housing.Position.x - 3.5f;
            yield return WalkTo(glassX - 1.5f);
            Assert.Less(X, glassX, "The glass stops the player.");
            yield return SwapWith(housing);
            Assert.AreEqual(SwapRejection.None, ability.LastResult, $"The rig's housing is in range from the glass. At {player.transform.position}");
            Assert.Greater(X, glassX, $"The swap carries the player through the glass. At {player.transform.position}");
        }

        //==================== LEVEL 3: OBSERVATION SECTION =====================
        private SecurityCamera GateCamera() => FindNamed("Detection Camera (over the gate)").GetComponent<SecurityCamera>();

        private ControlPanel Panel(string name) => FindNamed(name).GetComponent<ControlPanel>();

        // The swap rooms come after the first swap; tests that start there hand the swap over as the cutscene would.
        private static void AllowSwap()
        {
            Object.FindAnyObjectByType<OpeningControls>(FindObjectsInactive.Include).Allow(OpeningControls.Ability.Swap);
        }

        private Vector3 Feet => player.GetComponent<Swappable>().Anchor;

        // Aims exactly at a target and presses the real swap button: the same gesture and checks as a player's swap.
        private IEnumerator SwapAimedAt(Swappable target)
        {
            ability.HoldAim(target.Center - ability.Origin);
            yield return null;
            yield return Tap(SwapButton());
            yield return WaitRealUntil(() => !ability.IsGesturing && !ability.IsSwapping, 3f);
            ability.ReleaseAim();
            yield return WaitReal(0.4f);
        }

        // After a jump across the level the follow camera would still be gliding over; a player who walked there never sees
        // that, so the cameras are told to start fresh where they are.
        private static void SnapCameras()
        {
            foreach (Unity.Cinemachine.CinemachineCamera cam in Object.FindObjectsByType<Unity.Cinemachine.CinemachineCamera>(FindObjectsSortMode.None))
            {
                cam.PreviousStateIsValid = false;
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ObservationSection_EveryMoveTaughtSoFarWorks_TheSwapWaitsForTheFirstSwap()
        {
            yield return Load(Level03);
            Assert.IsNull(Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include), "No final exit: the section continues later.");
            Assert.IsFalse(ability.SwapAction.enabled, "The swap is not the player's yet.");
            float startX = X;
            float startY = player.transform.position.y;
            yield return Tap(keyboard.wKey);
            yield return WaitReal(0.25f);
            Assert.Greater(player.transform.position.y, startY + 0.5f, "W jumps.");
            yield return WaitRealUntil(() => player.IsGrounded, 2f);
            yield return HoldRun();
            yield return WaitReal(0.8f);
            Assert.Greater(player.Speed, 7f, $"Running works. {Describe()}");
            yield return Tap(keyboard.sKey);
            yield return WaitRealUntil(() => player.IsSliding, 0.6f);
            Assert.IsTrue(player.IsSliding, $"S slides. {Describe()}");
            yield return ReleaseAll();
            Assert.Greater(X, startX + 4f, "The player moves on.");
            Assert.IsFalse(ability.SwapAction.enabled, "Still no swap.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_WithoutObservingAnything_RunningReachesTheWatcherSwitch_UpTheWalkway_Unseen()
        {
            yield return Load(Level03);
            ControlPanel watcher = Panel("Watcher Switch (camera power)");
            ObservationSectionSequence seq = Object.FindAnyObjectByType<ObservationSectionSequence>(FindObjectsInactive.Include);
            float highest = player.transform.position.y;
            yield return HoldRun();
            float end = Time.realtimeSinceStartup + 40f;
            while (X < watcher.transform.position.x - 1f && Time.realtimeSinceStartup < end)
            {
                highest = Mathf.Max(highest, player.transform.position.y);
                yield return null;
            }

            yield return ReleaseAll();
            Assert.GreaterOrEqual(X, watcher.transform.position.x - 1f, $"The route leads to the gate room's switch with no observing. Stopped at {player.transform.position}");
            Assert.Greater(highest, 3.5f, "Up the raised walkway on the way.");
            Assert.IsFalse(FacilityUI.Current.IsReturning, "Nothing on the way fails the player.");
            Assert.IsFalse(seq.Breached, "The switch stands outside the camera's view.");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator ObservationSection_EveryObservationPoint_TheCameraComesDownAndPushesIn_NeverTowardsTheFloor_AndComesBack()
        {
            yield return Load(Level03);
            Transform rig = FindNamed("CM Observation Camera").transform;
            Unity.Cinemachine.CinemachineCamera lens = rig.GetComponent<Unity.Cinemachine.CinemachineCamera>();
            foreach (ObservationPoint point in Object.FindObjectsByType<ObservationPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                float floor = point.transform.position.y - 1f;
                Teleport(point.transform.position + new Vector3(0f, 1f, 0f));
                yield return WaitRealUntil(() => point.PromptText.Contains("OBSERVE"), 3f);
                Assert.AreEqual("[E]  OBSERVE", point.PromptText, $"'{point.name}' shows its prompt in range.");
                Assert.Greater(point.CameraAnchor.position.y, floor + 2f, $"'{point.name}': its camera stands well above the route floor.");
                yield return Tap(keyboard.eKey);
                yield return WaitRealUntil(() => point.IsObserving, 2f);
                float started = Time.realtimeSinceStartup;
                float lowest = float.MaxValue;
                Vector3 early = Vector3.zero;
                float earlyFieldOfView = 0f;
                while (Time.realtimeSinceStartup - started < 3f)
                {
                    lowest = Mathf.Min(lowest, Camera.main.transform.position.y);
                    if (early == Vector3.zero && Time.realtimeSinceStartup - started > 0.2f)
                    {
                        early = rig.position;
                        earlyFieldOfView = lens.Lens.FieldOfView;
                    }

                    yield return null;
                }

                Assert.AreEqual("CM Observation Camera", ActiveCamera(), $"'{point.name}' moves the view.");
                Assert.Greater(lowest, floor + 2f, $"'{point.name}': the view never sinks towards the floor. Lowest {lowest:0.00}, floor {floor:0.00}");
                Assert.Greater(Vector3.Distance(early, rig.position), 1f, $"'{point.name}': the camera keeps moving in, a dramatic move rather than a cut.");
                Assert.Less(lens.Lens.FieldOfView, earlyFieldOfView - 0.5f, $"'{point.name}': the lens tightens as it pushes in.");
                Vector3 seen = Camera.main.WorldToViewportPoint(point.LookTarget.position);
                Assert.IsTrue(seen.z > 0f && seen.x > 0.2f && seen.x < 0.8f && seen.y > 0.2f && seen.y < 0.8f, $"'{point.name}' frames its room. Look target at {seen}");
                yield return Tap(keyboard.eKey);
                yield return WaitRealUntil(() => !point.IsObserving && player.enabled && !player.ControlLocked, 4f);
                Assert.IsFalse(point.IsObserving, $"'{point.name}' returns.");
                Teleport(point.transform.position + new Vector3(-6f, 1f, 0f));
                yield return WaitReal(0.6f);
                Assert.AreEqual(string.Empty, point.PromptText, $"'{point.name}' hides its prompt out of range.");
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_EveryControl_IncludingTheSwap_IsThereInTheNextScene()
        {
            yield return Load(Level03);
            Assert.IsFalse(ability.SwapAction.enabled, "No swap before the first swap.");
            yield return Load(Level04);
            yield return WaitForTheLanding();
            Assert.IsTrue(player.JumpAction.enabled && player.SlideAction.enabled && ability.SwapAction.enabled, "Every control in the next scene.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_ObservingTheChamber_ThePromptAndCamera_TheFigureStandsStillThenFadesSlowly_AndStaysGone()
        {
            yield return Load(Level03);
            ObservationPoint point = FindNamed("Observation Point 2 (Silhouette Chamber)").GetComponent<ObservationPoint>();
            ObservedFigure figure = Object.FindAnyObjectByType<ObservedFigure>(FindObjectsInactive.Include);
            Teleport(point.transform.position + new Vector3(0f, 1f, 0f));
            yield return WaitRealUntil(() => point.PromptText.Contains("OBSERVE"), 3f);
            Assert.AreEqual("[E]  OBSERVE", point.PromptText, "The prompt in range.");
            // The figure's own timing (set on the component in the scene): it stands still, then fades over a while.
            float still = figure.StillSeconds, fade = figure.FadeSeconds;
            Assert.Greater(fade, 1f, "The fade is slow, never one step.");
            yield return Tap(keyboard.eKey);
            yield return WaitRealUntil(() => point.IsObserving, 2f);
            Assert.IsTrue(point.IsObserving, "E observes.");
            float startedAt = Time.realtimeSinceStartup;
            yield return WaitReal(still * 0.6f);
            Assert.AreEqual(1f, figure.Presence, 0.001f, "At first the figure just stands there.");
            yield return WaitRealUntil(() => Time.realtimeSinceStartup - startedAt > still + fade * 0.5f, 10f);
            Assert.AreEqual("CM Observation Camera", ActiveCamera(), "The view is on the chamber.");
            Assert.AreEqual("[E]  RETURN", Object.FindAnyObjectByType<ObservationCameraController>().ExitPromptText, "While observing, the prompt is the way back, with the real key.");
            Assert.AreEqual(string.Empty, point.PromptText, "The observe prompt is gone while observing.");
            Assert.That(figure.Presence, Is.InRange(0.05f, 0.95f), $"After {still:0.0} s it is fading, not gone at once.");
            yield return WaitRealUntil(() => figure.Gone, fade + 2f);
            Assert.IsTrue(figure.Gone, "Gone after the slow fade.");
            yield return Tap(keyboard.eKey);
            yield return WaitRealUntil(() => !point.IsObserving && player.enabled && !player.ControlLocked, 4f);
            Assert.IsFalse(point.IsObserving, "E again returns.");
            yield return WaitRealUntil(() => ActiveCamera() == "CM Follow Camera", 3f);
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), "Back to the gameplay camera.");
            yield return WaitRealUntil(() => point.PromptText.Contains("OBSERVE"), 3f);
            Assert.AreEqual("[E]  OBSERVE", point.PromptText, "The observe prompt is back.");
            yield return Tap(keyboard.eKey);
            yield return WaitReal(2.5f);
            Assert.IsTrue(figure.Gone, "A second look shows an empty chamber.");
            yield return Tap(keyboard.eKey);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ObservationSection_TheCameraWatchesTheGatePanels_BeingSeenIsABreach_Interception_Contained_Retry()
        {
            yield return Load(Level03);
            ObservationSectionSequence seq = Object.FindAnyObjectByType<ObservationSectionSequence>(FindObjectsInactive.Include);
            AccessDoor gate = FindNamed("Security Gate").GetComponent<AccessDoor>();
            ControlPanel first = Panel("Access Panel 1");
            ControlPanel second = Panel("Access Panel 2");
            ControlPanel watcher = Panel("Watcher Switch (camera power)");
            SecurityCamera cam = GateCamera();
            Assert.AreEqual(AccessDoor.DoorState.Closed, gate.State, "The gate is sealed.");
            Assert.IsTrue(cam.IsActive, "The camera over the gate watches from the start.");

            // Walking up to the panels with the camera on: seen, once the camera has had the player in view long enough.
            TeleportToFeet(new Vector3(second.transform.position.x - 0.8f, 3f, 0f));
            yield return WaitReal(1f);
            Assert.IsFalse(seq.Breached, $"A moment in view is not yet a breach. Detection {cam.Detection:0.00}");
            Assert.Greater(cam.Detection, 0.2f, "But the camera's alarm is building.");
            yield return WaitRealUntil(() => seq.Breached, 4f);
            Assert.IsTrue(seq.Breached, $"The camera sees the player at the panels. Stage {seq.Stage}");
            SecurityDrone[] launched = Object.FindObjectsByType<SecurityDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            yield return null;
            foreach (SecurityDrone drone in launched)
            {
                Assert.IsTrue(drone.transform.Find("Drone Hum (slot)").GetComponent<AudioSource>().isPlaying, $"'{drone.name}' hums as it launches.");
            }

            yield return WaitRealUntil(() => FacilityUI.Current.MessageText != null, 1f);
            Assert.AreEqual("SECURITY BREACH.", FacilityUI.Current.MessageText);
            Assert.IsTrue(!FacilityUI.Current.IsCutscene && player.enabled, "For a moment the player still has control while the alarm sounds.");
            yield return WaitRealUntil(() => FacilityUI.Current.IsCutscene, 3f);
            Assert.IsTrue(FacilityUI.Current.IsCutscene && !player.enabled, "Then the interception takes control.");
            yield return WaitReal(1.5f);
            Assert.AreEqual("CM Interception (wide)", ActiveCamera(), "A wide view shows both sides.");
            float behind = float.MaxValue, ahead = float.MaxValue;
            foreach (SecurityDrone drone in Object.FindObjectsByType<SecurityDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                float dx = drone.transform.position.x - X;
                if (dx < 0f) behind = Mathf.Min(behind, -dx); else ahead = Mathf.Min(ahead, dx);
            }

            Assert.Less(behind, 6f, "Drones close in from behind.");
            Assert.Less(ahead, 6f, "And from ahead: surrounded.");
            yield return WaitRealUntil(() => FacilityUI.Current.MessageText == "CONTAINED", 5f);
            Assert.AreEqual("CONTAINED", FacilityUI.Current.MessageText, "The capture.");
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning, 8f);
            yield return WaitReal(0.5f);
            Assert.IsFalse(first.IsOn || second.IsOn || watcher.IsOn, "The retry: panels and switch are off again.");
            Assert.IsTrue(gate.IsLocked, "The gate is locked again.");
            Assert.IsTrue(cam.IsActive && !cam.IsAlarmed, "The camera watches again, its alarm cleared.");
            Assert.IsFalse(seq.Breached, "The breach can happen again.");
            Assert.AreEqual("Waiting", seq.Stage);
            foreach (SecurityDrone drone in launched)
            {
                Assert.IsFalse(drone.transform.Find("Drone Hum (slot)").GetComponent<AudioSource>().isPlaying, $"'{drone.name}' is silent again in its hatch.");
            }

            Assert.IsTrue(player.enabled && !GameplayHold.Active, "Control is back.");
            Assert.Less(X, watcher.transform.position.x, "Back at the start of the gate room, before the switch.");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_AGlimpseOfTheCameraIsForgiven_ItsAlarmBuildsUpThenCoolsDown()
        {
            yield return Load(Level03);
            ObservationSectionSequence seq = Object.FindAnyObjectByType<ObservationSectionSequence>(FindObjectsInactive.Include);
            ControlPanel watcher = Panel("Watcher Switch (camera power)");
            SecurityCamera cam = GateCamera();
            Assert.AreEqual(2f, cam.DetectionSeconds, 0.01f, "The level gives its cameras a build-up.");

            // Into the camera's view at the panels, and out again before the build-up is complete.
            TeleportToFeet(new Vector3(Panel("Access Panel 2").transform.position.x - 0.8f, 3f, 0f));
            yield return WaitReal(1f);
            Assert.IsTrue(cam.IsSeeing, "In view.");
            float built = cam.Detection;
            Assert.Greater(built, 0.2f, "The alarm builds up while the player is seen.");
            Assert.Less(built, 1f, "Not yet complete.");
            TeleportToFeet(new Vector3(watcher.transform.position.x - 0.8f, 3f, 0f));
            yield return WaitReal(0.4f);
            Assert.IsFalse(cam.IsSeeing, "Out of view.");
            Assert.Less(cam.Detection, built, "It cools down out of view.");
            yield return WaitReal(2f);
            Assert.AreEqual(0f, cam.Detection, 0.001f, "Cooled right down.");
            Assert.IsFalse(seq.Breached || cam.IsAlarmed || FacilityUI.Current.IsCutscene || FacilityUI.Current.IsReturning, "A glimpse is forgiven: no breach, no drones, control kept.");
            Assert.IsTrue(player.enabled);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ObservationSection_SwitchingOffTheWatcher_ThenThePanels_OpensTheGate_Unseen_AndTheRouteGoesOn()
        {
            yield return Load(Level03);
            ObservationSectionSequence seq = Object.FindAnyObjectByType<ObservationSectionSequence>(FindObjectsInactive.Include);
            AccessDoor gate = FindNamed("Security Gate").GetComponent<AccessDoor>();
            ControlPanel watcher = Panel("Watcher Switch (camera power)");
            SecurityCamera cam = GateCamera();
            TeleportToFeet(new Vector3(watcher.transform.position.x - 0.8f, 3f, 0f));
            yield return WaitReal(0.6f);
            Assert.IsFalse(seq.Breached, "The switch is out of the camera's view.");
            Assert.AreEqual("[E]  CAMERA OFF", watcher.PromptText);
            yield return Tap(keyboard.eKey);
            yield return WaitReal(0.3f);
            Assert.IsTrue(watcher.IsOn, "E works the switch.");
            Assert.AreEqual("Button_Press", watcher.LastPressClip != null ? watcher.LastPressClip.name : "none", "The switch is heard.");
            Assert.IsFalse(cam.IsActive, "The switch turns the camera off.");
            foreach (ControlPanel panel in new[] { Panel("Access Panel 2"), Panel("Access Panel 1") })
            {
                TeleportToFeet(new Vector3(panel.transform.position.x - 0.8f, 3f, 0f));
                yield return WaitReal(0.4f);
                yield return Tap(keyboard.eKey);
                yield return WaitReal(0.3f);
                Assert.IsTrue(panel.IsOn, $"'{panel.name}' answers E. {panel.PromptText}");
            }

            Assert.IsFalse(seq.Breached, "With the watcher off nobody sees the player.");
            yield return WaitReal(0.6f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, gate.State, "The gate waits before it opens.");
            Assert.AreEqual(0, gate.MovementSoundsPlayed, "Silent until it moves.");
            float closedY = gate.transform.position.y;
            yield return WaitRealUntil(() => gate.LockCuesPlayed > 0, 8f);
            Assert.AreEqual(1, gate.LockCuesPlayed, "The first click: the handle has turned and pushed in.");
            float lockHeardAt = Time.realtimeSinceStartup;
            Assert.AreEqual(0, gate.MovementSoundsPlayed, "The gate has not started to rise yet.");
            Assert.AreEqual(closedY, gate.transform.position.y, 0.001f, "Still shut while the lock turns.");
            yield return WaitRealUntil(() => gate.MovementSoundsPlayed > 0, 8f);
            Assert.Greater(gate.transform.position.y, closedY, "The second click starts as the gate goes up, not before.");
            Assert.Greater(Time.realtimeSinceStartup - lockHeardAt, 0.3f, "The two clicks are heard one after the other.");
            yield return WaitRealUntil(() => gate.State == AccessDoor.DoorState.Open, 8f);
            Assert.AreEqual(AccessDoor.DoorState.Open, gate.State, $"The gate opens. Stage {seq.Stage}");
            Assert.AreEqual(1, gate.MovementSoundsPlayed, "Its sound played once.");
            yield return WalkTo(144f);
            Assert.GreaterOrEqual(X, 143f, $"Through the gate into the next room. At {player.transform.position}");
            Assert.IsFalse(seq.Breached || FacilityUI.Current.IsReturning, "Unseen, nothing fails.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_TheFirstSwap_ACutsceneThroughTheRealSwap_ThenTheSwapIsTheirs()
        {
            yield return Load(Level03);
            FirstSwapSequence first = Object.FindAnyObjectByType<FirstSwapSequence>(FindObjectsInactive.Include);
            Swappable crate = FindNamed("First Swap Crate").GetComponent<Swappable>();
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            TeleportToFeet(new Vector3(144f, 3f, 0f));
            yield return WaitReal(0.6f);
            Assert.IsFalse(ability.SwapAction.enabled, "No swap yet.");
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => first.Stage != "Waiting", 6f);
            Release(keyboard.dKey);
            Assert.AreNotEqual("Waiting", first.Stage, $"Walking up to the raised platform starts the first swap. At {player.transform.position}");
            bool sawGesture = false, sawHeldCamera = false, sawCutscene = false;
            float end = Time.realtimeSinceStartup + 12f;
            while (!first.Finished && Time.realtimeSinceStartup < end)
            {
                sawGesture |= ability.IsGesturing || ability.IsSwapping;
                sawHeldCamera |= ActiveCamera() == "CM First Swap (held)";
                sawCutscene |= FacilityUI.Current.IsCutscene;
                yield return null;
            }

            Assert.IsTrue(first.Finished, $"The cutscene ends. Stage {first.Stage}");
            Assert.IsTrue(sawCutscene, "Control is taken for it.");
            Assert.IsTrue(sawHeldCamera, "The camera holds on the moment.");
            Assert.IsTrue(sawGesture, "The real swap gesture plays (the arm, the fist, the exchange).");
            Assert.IsTrue(first.Swapped, $"The swap is accepted. {ability.LastResult}");
            yield return WaitReal(0.4f);
            Assert.Greater(Feet.y, 5.1f, $"The protagonist stands on the platform. Feet {Feet}");
            Assert.IsTrue(player.IsGrounded, "On solid ground, not floating.");
            Assert.Less(crate.Center.y, 4.5f, $"The crate is down where they stood. Crate at {crate.Center}");
            Assert.IsTrue(ability.SwapAction.enabled, "The swap is theirs now.");
            Assert.IsTrue(player.enabled && !player.ControlLocked && !FacilityUI.Current.IsCutscene, "Control is back.");
            yield return WaitRealUntil(() => ActiveCamera() == "CM Follow Camera", 3f);
            Assert.AreEqual("CM Follow Camera", ActiveCamera());
            yield return WaitRealUntil(() => guide.CurrentHint == "Swap", 2f);
            Assert.AreEqual("Swap", guide.CurrentHint, "The swap keys are shown once it is theirs.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_SwappingThroughGlass_CarriesThePlayerPastThePane()
        {
            yield return Load(Level03);
            AllowSwap();
            GameObject corridor = FindNamed("Room 6 Glass Corridor");
            Swappable crate = FindNamed("Glass Corridor Crate").GetComponent<Swappable>();
            float glassX = corridor.GetComponentInChildren<Partition>(true).GetComponent<Collider>().bounds.min.x;
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            TeleportToFeet(new Vector3(glassX - 2.5f, corridor.transform.position.y, 0f));
            SnapCameras();
            yield return WaitReal(0.8f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X > glassX - 1f, 3f);
            yield return WaitReal(0.5f);
            Release(keyboard.dKey);
            Assert.Greater(X, glassX - 1.2f, $"The player walks up to the glass. {Describe()}");
            Assert.Less(X, glassX, "The glass stops the player.");
            Assert.AreEqual("Swap Through Glass", guide.CurrentHint, "The hint names the glass.");
            yield return SwapWith(crate);
            Assert.AreEqual(SwapRejection.None, ability.LastResult, $"The crate beyond the glass is in sight and in reach. At {player.transform.position}");
            Assert.Greater(X, glassX, $"The swap carries the player through the glass. At {player.transform.position}");
            Assert.Less(crate.Center.x, glassX, "The crate is left on this side.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_TheMovingPlatform_CarriesThePlayerOverTheGap_FlushWithBothFloors()
        {
            yield return Load(Level03);
            GameObject crossing = FindNamed("Room 7 Crossing");
            float floorY = crossing.transform.position.y;
            MovingPlatform platform = FindNamed("Moving Platform (crossing)").GetComponent<MovingPlatform>();
            Bounds gap = crossing.GetComponentInChildren<TraversalHazard>(true).GetComponent<Collider>().bounds;
            TeleportToFeet(new Vector3(gap.min.x - 2f, floorY, 0f));
            SnapCameras();
            yield return WaitReal(0.6f);
            Assert.AreEqual(floorY, platform.GetComponent<Collider>().bounds.max.y, 0.05f, "The platform's top is level with the floors.");
            yield return WaitRealUntil(() => platform.Progress < 0.02f, 12f);
            TeleportToFeet(platform.GetComponent<Collider>().bounds.center + new Vector3(0f, 0.25f, 0f));
            yield return WaitRealUntil(() => platform.Progress > 0.98f, 10f);
            Assert.Greater(platform.Progress, 0.98f, "The platform reaches the far side.");
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X > gap.max.x + 1f, 3f);
            Release(keyboard.dKey);
            yield return WaitReal(0.3f);
            Assert.Greater(X, gap.max.x + 1f, $"Carried over the gap and off onto the far floor. At {player.transform.position}");
            Assert.Greater(Feet.y, floorY - 0.1f, "Never dropped into the pit.");
            Assert.IsFalse(FacilityUI.Current.IsReturning);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_TheEntranceDoorShutsBehindTheWalkIn_AndTheWritingIsPaintedOnTheWall()
        {
            yield return Load(Level03);
            WalkIn walk = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            AccessDoor door = FindNamed("Entrance Door (closes behind)").GetComponent<AccessDoor>();
            Assert.IsTrue(walk.Played, "The level opens on the walk in.");
            yield return WaitRealUntil(() => door.State == AccessDoor.DoorState.Closed, 3f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The door has shut behind the protagonist.");
            Assert.IsTrue(door.IsLocked, "And stays locked.");
            Assert.Greater(X, door.transform.position.x + 1f, "The protagonist is through, clear of it.");
            Assert.AreEqual(1, door.MovementSoundsPlayed, "Its sound played once, as it started to close.");

            // The writing in the gallery: depth tested paint, on the wall's face.
            TeleportToFeet(new Vector3(50f, 0f, 0f));
            yield return WaitReal(0.6f);
            foreach (string name in new[] { "Writing MEMORY", "Writing DRONES" })
            {
                MeshRenderer writing = FindNamed(name).GetComponent<MeshRenderer>();
                Assert.AreEqual("TheSpaceBetween/Wall Writing", writing.sharedMaterial.shader.name, $"'{name}' is painted, not drawn over everything.");
                Vector3 front = writing.bounds.center + Vector3.back * 0.5f;
                bool wall = Physics.Raycast(front, Vector3.forward, out RaycastHit hit, 1f, ~0, QueryTriggerInteraction.Ignore);
                Assert.IsTrue(wall, $"'{name}' has a wall right behind it.");
                Assert.AreEqual(0.5f, hit.distance, 0.06f, $"'{name}' lies on the wall's face ({hit.collider.name} at {hit.distance:F2}).");
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Settings_JumpKey_SwitchesBetweenWAndSpace_AtOnce_AndThePromptsFollow()
        {
            yield return Load(Level03);
            FacilityUI ui = FacilityUI.Current;
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            TeleportToFeet(new Vector3(6f, 0f, 0f));
            yield return WaitReal(0.6f);
            yield return Tap(keyboard.escapeKey);
            Assert.IsTrue(ui.Choose("Settings"));
            yield return null;
            Assert.AreEqual("W", ui.ControlText("Jump", false), "Jump starts on W.");

            ui.StepSetting("Jump Key", 1);
            Assert.AreEqual("SPACE", ui.ControlText("Jump", false), "The controls list shows the new key at once.");
            Assert.AreEqual("SPACE", guide.KeyLabel("Jump", TutorialGuide.InputDevice.KeyboardMouse).ToUpperInvariant(), "And the prompts read it too.");
            yield return Tap(keyboard.escapeKey);
            yield return Tap(keyboard.escapeKey);
            Assert.IsFalse(ui.IsPaused);
            yield return WaitReal(0.4f);

            float ground = Feet.y;
            yield return Tap(keyboard.wKey);
            yield return WaitReal(0.25f);
            Assert.AreEqual(ground, Feet.y, 0.05f, "W no longer jumps.");
            yield return Tap(keyboard.spaceKey);
            yield return WaitReal(0.25f);
            Assert.Greater(Feet.y, ground + 0.5f, "Space jumps.");
            yield return WaitRealUntil(() => player.IsGrounded, 3f);

            yield return Tap(keyboard.escapeKey);
            Assert.IsTrue(ui.Choose("Settings"));
            yield return null;
            ui.StepSetting("Jump Key", -1);
            Assert.AreEqual("W", ui.ControlText("Jump", false), "And back to W.");
            yield return Tap(keyboard.escapeKey);
            yield return Tap(keyboard.escapeKey);
            yield return WaitReal(0.4f);
            yield return Tap(keyboard.wKey);
            yield return WaitReal(0.25f);
            Assert.Greater(Feet.y, ground + 0.5f, "W jumps again.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Protagonist_StandsOnTheFloor_AndASlideDragsDustAtTheHeels_ThatStopsWithIt()
        {
            yield return Load(Level03);
            TeleportToFeet(new Vector3(6f, 0f, 0f));
            yield return WaitReal(1f);
            Assert.IsTrue(player.IsGrounded);
            Physics.Raycast(Feet + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 2f, ~0, QueryTriggerInteraction.Ignore);
            float sole = LowestPointOfTheBody() - floor.point.y;
            Assert.That(sole, Is.InRange(-0.02f, 0.05f), $"Standing, the feet are on the floor (they stood 0.11 above it). Sole {sole:F3}");

            TraversalEffects effects = player.GetComponent<TraversalEffects>();
            ParticleSystem drag = player.transform.Find("Body/FX Slide Drag").GetComponent<ParticleSystem>();
            Assert.IsFalse(effects.SlideEffectOn);
            Press(keyboard.leftShiftKey);
            Press(keyboard.dKey);
            yield return WaitReal(0.8f);
            yield return Tap(keyboard.sKey);
            yield return WaitRealUntil(() => player.IsSliding, 1f);
            Assert.IsTrue(player.IsSliding, $"S slides. {Describe()}");
            yield return WaitReal(0.25f);
            Assert.IsTrue(effects.SlideEffectOn, "The drag plays while sliding.");
            Assert.Greater(drag.particleCount, 0, "Dust is dragged at the heels.");
            Release(keyboard.dKey);
            Release(keyboard.leftShiftKey);
            yield return WaitRealUntil(() => !player.IsSliding, 4f);
            yield return null;
            Assert.IsFalse(effects.SlideEffectOn, "It stops with the slide.");
            yield return WaitReal(0.6f);
            Assert.AreEqual(0, drag.particleCount, "Nothing is left hanging in the air.");
        }

        // The lowest point of the protagonist's skinned body in its current pose, in world space.
        private float LowestPointOfTheBody()
        {
            SkinnedMeshRenderer skin = player.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            Matrix4x4 toWorld = skin.transform.localToWorldMatrix;
            float lowest = float.MaxValue;
            foreach (Vector3 vertex in mesh.vertices)
            {
                lowest = Mathf.Min(lowest, toWorld.MultiplyPoint3x4(vertex).y);
            }

            Object.Destroy(mesh);
            return lowest;
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_OnTheMovingPlatform_ThePlayerStandsWalksAndJumps_WithoutFalling()
        {
            yield return Load(Level03);
            GameObject crossing = FindNamed("Room 7 Crossing");
            float floorY = crossing.transform.position.y;
            MovingPlatform platform = FindNamed("Moving Platform (crossing)").GetComponent<MovingPlatform>();
            Collider top = platform.GetComponent<Collider>();
            PlayerAnimationDriver driver = player.GetComponentInChildren<PlayerAnimationDriver>();
            Bounds gap = crossing.GetComponentInChildren<TraversalHazard>(true).GetComponent<Collider>().bounds;
            TeleportToFeet(new Vector3(gap.min.x - 2f, floorY, 0f));
            SnapCameras();
            yield return WaitReal(0.6f);
            yield return WaitRealUntil(() => platform.Progress < 0.02f, 12f);

            // Dropped on just before it sets off, so the landing and the ride are both on a moving platform.
            TeleportToFeet(new Vector3(top.bounds.min.x + 0.6f, top.bounds.max.y + 0.6f, 0f));
            yield return WaitRealUntil(() => platform.Progress > 0.05f, 6f);
            int frames = 0, airborne = 0;
            var states = new HashSet<string>();
            float until = Time.realtimeSinceStartup + 0.6f;
            while (Time.realtimeSinceStartup < until && platform.Progress < 0.95f)
            {
                frames++;
                airborne += player.IsGrounded ? 0 : 1;
                states.Add(driver.CurrentState);
                yield return null;
            }

            Assert.Greater(frames, 10);
            Assert.AreEqual(0, airborne, $"Riding, the player stands on the platform every frame ({airborne} of {frames} in the air).");
            Assert.IsFalse(states.Contains("Fall") || states.Contains("Jump"), $"Riding never plays the air animations: {string.Join(", ", states)}.");

            // Walking along it.
            float walkSeconds = Mathf.Clamp((top.bounds.size.x - 1.2f) / 6f * 0.5f, 0.1f, 0.3f);
            float before = X - top.bounds.center.x;
            Press(keyboard.dKey);
            yield return WaitReal(walkSeconds);
            Release(keyboard.dKey);
            yield return WaitReal(0.15f);
            Assert.Greater(X - top.bounds.center.x, before + 0.3f, $"The player walks along the platform. {Describe()}");
            Assert.IsTrue(player.IsGrounded, $"Still standing on it after walking. {Describe()}");

            // Jumping from it, and landing back on it: the jump keeps the platform's speed.
            float topY = top.bounds.max.y;
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => Feet.y > topY + 0.8f, 1f);
            Assert.Greater(Feet.y, topY + 0.8f, $"The player jumps from the moving platform. {Describe()}");
            yield return WaitRealUntil(() => player.IsGrounded, 3f);
            Assert.IsTrue(player.IsGrounded, "Lands again.");
            Assert.AreEqual(top.bounds.max.y, Feet.y, 0.2f, $"A jump straight up lands back on the moving platform. {Describe()}");
            Assert.IsFalse(FacilityUI.Current.IsReturning);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ObservationSection_TheVerticalShaft_SwapUpLedgeByLedge_OnSolidLedges_NoStageSkipped_IntoTheOverlook()
        {
            yield return Load(Level03);
            AllowSwap();
            Vector3 o = FindNamed("Room 8 Vertical Shaft").transform.position;
            Swappable[] crates =
            {
                FindNamed("Shaft Crate 1 (ledge 1)").GetComponent<Swappable>(),
                FindNamed("Shaft Crate 2 (ledge 2)").GetComponent<Swappable>(),
                FindNamed("Shaft Crate 3 (landing)").GetComponent<Swappable>()
            };
            float[] ledgeTops = { 3f, 6f, 9f };
            TeleportToFeet(o + new Vector3(6.5f, 0f, 0f));
            SnapCameras();
            yield return WaitReal(1f);

            // From the floor the crate two ledges up is hidden by its own ledge.
            yield return SwapAimedAt(crates[1]);
            Assert.AreEqual(SwapRejection.LineOfSightBlocked, ability.LastResult, "The crate on ledge 2 is hidden by its ledge from the floor.");
            Assert.Less(Feet.y, o.y + 0.5f, "Still on the floor.");

            for (int i = 0; i < 3; i++)
            {
                yield return SwapAimedAt(crates[i]);
                Assert.AreEqual(SwapRejection.None, ability.LastResult, $"Stage {i + 1}: the next crate is in sight and in reach. At {player.transform.position}");
                yield return WaitReal(0.3f);
                Assert.IsTrue(player.IsGrounded, $"Stage {i + 1}: the player stands on a solid ledge.");
                Assert.AreEqual(o.y + ledgeTops[i], Feet.y, 0.35f, $"Stage {i + 1}: up one ledge. Feet {Feet}");
                if (i == 0)
                {
                    yield return SwapAimedAt(crates[2]);
                    Assert.AreEqual(SwapRejection.LineOfSightBlocked, ability.LastResult, "From ledge 1 the landing's crate is hidden: no stage can be skipped.");
                    Assert.AreEqual(o.y + ledgeTops[0], Feet.y, 0.35f, "Still on ledge 1.");
                }
            }

            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X > o.x + 23f, 6f);
            Release(keyboard.dKey);
            Assert.Greater(X, o.x + 22f, $"From the landing through the raised opening into the overlook. At {player.transform.position}");
            Assert.AreEqual(o.y + 9f, Feet.y, 0.35f, "On the overlook's floor.");
            Assert.IsFalse(FacilityUI.Current.IsReturning);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_RoomsAheadWaitSwitchedOff_TheNextOneComesOnWithinTwentyMetres_AndBacktrackingIsSafe()
        {
            yield return Load(Level03);
            RoomActivation activation = Object.FindAnyObjectByType<RoomActivation>(FindObjectsInactive.Include);
            Assert.AreEqual(9, activation.Rooms.Count, "Every room of the section is managed.");
            Assert.AreEqual(20f, activation.AheadMargin, 0.01f);
            Assert.IsTrue(activation.Rooms[0].activeSelf, "The room in play is on.");
            for (int i = 2; i < activation.Rooms.Count; i++)
            {
                Assert.IsFalse(activation.Rooms[i].activeSelf, $"'{activation.Rooms[i].name}' waits switched off.");
            }

            int all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int on = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length;
            int lightsAll = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int lightsOn = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
            Debug.Log($"[RoomActivation] L03 at the start: renderers {on} of {all}, lights {lightsOn} of {lightsAll}.");
            Assert.Less(on, all / 2, $"Most of the section is not drawn at the start: {on} of {all} renderers.");

            TeleportToFeet(new Vector3(125f, 3f, 0f));
            yield return WaitReal(1f);
            Assert.IsTrue(activation.Rooms[3].activeSelf, "The gate room is on.");
            Assert.IsTrue(activation.Rooms[4].activeSelf, "The next room, within twenty metres, is on before it is reached.");
            Assert.IsFalse(activation.Rooms[0].activeSelf, "Rooms far behind are off.");
            for (int i = 5; i < activation.Rooms.Count; i++)
            {
                Assert.IsFalse(activation.Rooms[i].activeSelf, $"'{activation.Rooms[i].name}' is still off.");
            }

            TeleportToFeet(new Vector3(45f, 0f, 0f));
            yield return null;
            yield return null;
            Assert.IsTrue(activation.Rooms[1].activeSelf, "Going back: a room the player is put into is on at once.");
            yield return WaitReal(0.5f);
            Assert.IsTrue(player.IsGrounded && Feet.y > -0.3f, $"No missing floor on the way back. Feet {Feet}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_TheWalkInPlaysOnlyAtTheStart_StartingFurtherOnSkipsIt()
        {
            yield return Load(Level03);
            WalkIn first = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            Assert.IsTrue(first.Played && first.Finished, $"Opened at the start, the section opens on the walk in. Stage {first.Stage}");
            Assert.AreEqual(first.StopAt.position.x, X, 0.1f, "Control comes back where the walk stops.");
            Assert.IsTrue(player.enabled && player.IsGrounded && !player.ControlLocked, "Standing, with control.");

            // As Continue does: the section loaded at its third room.
            FacilityUI.Current.LoadScene(Level03, string.Empty, 2);
            WalkIn again = null;
            yield return WaitRealUntil(() => (again = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include)) != null && again != first, 15f);
            Assert.IsTrue(again != null && again != first, "The section loads again.");
            yield return null;
            Gather();
            yield return WaitRealUntil(() => FacilityUI.Current != null && !FacilityUI.Current.LoadingVisible, 6f);
            yield return WaitReal(0.5f);
            Assert.IsFalse(again.Played, $"Starting further on skips the walk in. Stage {again.Stage}");
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            Assert.IsTrue(session.Sections[2].Area.Contains(player.transform.position + Vector3.up), $"At the third room. At {player.transform.position}");
            Assert.IsTrue(player.enabled && !player.ControlLocked && !FacilityUI.Current.IsCutscene, "With control.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ObservationSection_TheHoleAtTheEnd_ACutsceneJumpIn_ThenTheContainmentWingOpensOnTheLanding_Unhurt()
        {
            yield return Load(Level03);
            AllowSwap();
            HoleJump hole = Object.FindAnyObjectByType<HoleJump>(FindObjectsInactive.Include);
            Assert.NotNull(hole, "The section ends at a hole.");
            Assert.AreEqual(Level04, hole.NextScene);
            Vector3 edge = Marker("Hole Edge");
            ShowAllRooms();
            TeleportToFeet(edge + new Vector3(-9f, 0f, 0f));
            SnapCameras();
            yield return WaitReal(0.8f);
            Assert.IsTrue(player.IsGrounded, $"Standing in the Overlook, before the hole. Feet {Feet}");

            // Walking to the end of the Overlook hands over to the cutscene.
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => hole.Started, 6f);
            yield return ReleaseAll();
            Assert.IsTrue(hole.Started, $"Walking to the end starts the cutscene. At {player.transform.position}");
            Assert.IsTrue(FacilityUI.Current.IsCutscene && GameplayHold.Active, "Control is held: a cutscene, not a fall.");
            // On to the edge and straight into the jump: the protagonist never stands still on the way.
            float lastX = X, stillFor = 0f, longestStill = 0f, takeOffX = float.NaN, takeOffFeet = float.NaN;
            string seenCamera = null;
            yield return WaitRealUntil(() =>
            {
                stillFor = Mathf.Abs(X - lastX) < 0.001f ? stillFor + Time.unscaledDeltaTime : 0f;
                longestStill = Mathf.Max(longestStill, stillFor);
                lastX = X;
                if (hole.Stage == "Jumping" && float.IsNaN(takeOffX))
                {
                    takeOffX = X;
                    takeOffFeet = Feet.y;
                    seenCamera = ActiveCamera();
                }

                return hole.Dropped;
            }, 8f);
            Assert.IsTrue(hole.Dropped, $"They jump in. Stage {hole.Stage}");
            Assert.Less(longestStill, 0.1f, "No stop at the edge: the jump comes straight out of the stride.");
            Assert.AreEqual(edge.x, takeOffX, 0.6f, "The jump starts at the edge.");
            Assert.AreEqual(edge.y, takeOffFeet, 0.4f, "From the floor at the edge.");
            Assert.AreEqual("CM Hole Jump (held)", seenCamera, "The held camera frames the hole.");
            yield return WaitRealUntil(() => FacilityUI.Current == null || FacilityUI.Current.Darkness > 0.95f, 4f);
            Assert.Less(Feet.y, edge.y - 3f, $"Well down the hole before the view is black. Feet {Feet}");
            Assert.IsNull(FacilityUI.Current.MessageText, "Never POSITION LOST.");

            // The next level opens on the landing.
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level04, 20f);
            Assert.AreEqual(Level04, SceneManager.GetActiveScene().name, "The hole leads to the Containment Wing.");
            yield return null;
            Gather();
            HoleLanding landing = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include);
            Assert.NotNull(landing, "The Containment Wing opens with the landing.");
            float landY = landing.LandAt.position.y;
            bool fromAbove = false, held = true, rolled = false, positionLost = false;
            string camera = null;
            yield return WaitRealUntil(() =>
            {
                if (landing.Stage == "Falling")
                {
                    fromAbove |= Feet.y > landY + 4f;
                    held &= FacilityUI.Current.IsCutscene && GameplayHold.Active;
                    camera = ActiveCamera();
                }

                rolled |= IsRolling();
                positionLost |= FacilityUI.Current.IsReturning || FacilityUI.Current.MessageText != null;
                return landing.Finished;
            }, 25f);
            Assert.IsTrue(landing.Played && landing.Finished, $"The level opens on the landing. Stage {landing.Stage}");
            Assert.IsTrue(fromAbove, "They drop in from above.");
            Assert.IsTrue(held, "Held as a cutscene all the way down.");
            Assert.AreEqual("CM Landing (held)", camera, "The held camera frames the landing.");
            Assert.Greater(landing.ImpactSpeed, 10f, "A real drop, at speed.");
            Assert.IsTrue(landing.Rolled && rolled, "They land in the landing roll.");
            Assert.IsFalse(positionLost, "No POSITION LOST: the drop does them no harm.");
            yield return WaitReal(0.3f);
            Assert.IsTrue(player.enabled && !player.ControlLocked && !FacilityUI.Current.IsCutscene && !GameplayHold.Active, "Control comes back.");
            Assert.IsTrue(player.IsGrounded && Mathf.Abs(Feet.y - landY) < 0.3f, $"Standing on the floor. Feet {Feet}");
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            Assert.IsTrue(session.Sections[0].Area.Contains(player.transform.position + Vector3.up), $"In the first room. At {player.transform.position}");
            float from = X;
            Press(keyboard.dKey);
            yield return WaitReal(0.6f);
            yield return ReleaseAll();
            Assert.Greater(X, from + 1f, "And they walk on.");
            yield return WaitRealUntil(() => ActiveCamera() == "CM Follow Camera", 3f);
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), "Back to the gameplay camera.");
        }

        //==================== LEVEL 4 =====================
        // L04 opens with the protagonist landing from the hole above; tests of the level itself start once control is back.
        private IEnumerator WaitForTheLanding()
        {
            HoleLanding landing = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include);
            if (landing != null)
            {
                yield return WaitRealUntil(() => landing.Finished, 20f);
                Assert.IsTrue(landing.Finished, $"The landing hands control back. Stage {landing.Stage}");
                yield return WaitReal(0.3f);
            }
        }

        private bool IsRolling()
        {
            Animator animator = player.GetComponentInChildren<Animator>();
            return animator != null && (animator.GetCurrentAnimatorStateInfo(0).IsName("Roll")
                                        || (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Roll")));
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04_TheLandingPlaysOnlyAtTheStart_StartingFurtherOnSkipsIt()
        {
            yield return Load(Level04);
            HoleLanding first = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include);
            yield return WaitForTheLanding();
            Assert.IsTrue(first.Played, "Opened at the start, the level opens on the landing.");

            // As Continue does: the level loaded at its second room.
            FacilityUI.Current.LoadScene(Level04, string.Empty, 1);
            HoleLanding again = null;
            yield return WaitRealUntil(() => (again = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include)) != null && again != first, 15f);
            Assert.IsTrue(again != null && again != first, "The level loads again.");
            yield return null;
            Gather();
            yield return WaitRealUntil(() => FacilityUI.Current != null && !FacilityUI.Current.LoadingVisible, 6f);
            yield return WaitReal(0.5f);
            Assert.IsFalse(again.Played, $"Starting further on skips the landing. Stage {again.Stage}");
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            Assert.IsTrue(session.Sections[1].Area.Contains(player.transform.position + Vector3.up), $"At the second room. At {player.transform.position}");
            Assert.IsTrue(player.enabled && player.IsGrounded && !player.ControlLocked, "Standing, with control.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04_TheLevelOpensBesideAWreckedDrone_SparkingAndFlashing_InViewOfTheLanding()
        {
            yield return Load(Level04);
            GameObject wreck = FindNamed("Wrecked Drone (sparking)");
            Assert.NotNull(wreck, "A wrecked drone lies at the start.");
            Assert.IsNull(wreck.GetComponentInChildren<SecurityDrone>(true), "Only a wreck: no drone behaviour.");
            Assert.IsFalse(wreck.GetComponentInChildren<DroneRotors>(true).enabled, "Its rotors are still.");
            ElectricSparks[] sparks = wreck.GetComponentsInChildren<ElectricSparks>();
            Assert.AreEqual(2, sparks.Length, "Sparks at the torn rotor and at the broken camera.");

            // It is in the frame while the protagonist drops in.
            HoleLanding landing = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include);
            yield return WaitRealUntil(() => landing.Stage == "Falling", 5f);
            Vector3 seen = Camera.main.WorldToViewportPoint(wreck.transform.position);
            Assert.IsTrue(seen.z > 0f && seen.x > 0.05f && seen.x < 0.95f && seen.y > 0.02f && seen.y < 0.95f, $"The wreck is in the landing's frame. Viewport {seen}");

            // It sparks, again and again, with a flash of light.
            int before = sparks[0].Bursts + sparks[1].Bursts;
            float flash = 0f;
            int flying = 0;
            ParticleSystem main = sparks[0].GetComponentInChildren<ParticleSystem>();
            yield return WaitRealUntil(() =>
            {
                flash = Mathf.Max(flash, sparks[0].Flash);
                flying = Mathf.Max(flying, main.particleCount);
                return false;
            }, 4f);
            Assert.GreaterOrEqual(sparks[0].Bursts + sparks[1].Bursts - before, 2, "Burst after burst.");
            Assert.Greater(flash, 1f, "The light flashes with the sparks.");
            Assert.Greater(flying, 5, "Sparks fly.");

            // Beside the route, never in the way.
            foreach (Renderer r in wreck.GetComponentsInChildren<Renderer>())
            {
                if (!(r is ParticleSystemRenderer) && !(r is LineRenderer))
                {
                    Assert.Greater(r.bounds.min.z, 0.55f, $"'{r.name}' stays behind the route.");
                }
            }

            yield return WaitForTheLanding();
            float past = wreck.transform.position.x + 3f;
            yield return WalkTo(past);
            Assert.GreaterOrEqual(X, past, $"The player walks past the wreck. At {player.transform.position}");
            Assert.IsTrue(player.IsGrounded && Mathf.Abs(Feet.y) < 0.2f, $"On the floor. Feet {Feet}");
        }

        [UnityTest]
        public IEnumerator Level04_LookingIntoTheLitCell_IsRememberedForTheExterior()
        {
            NarrativeFlags.ClearAll();
            yield return Load(Level04);
            yield return WaitForTheLanding();
            ObservedFlag flag = Object.FindAnyObjectByType<ObservedFlag>(FindObjectsInactive.Include);
            ObservationPoint point = flag.GetComponent<ObservationPoint>();
            Assert.AreEqual(NarrativeFlags.SawOccupiedCell, flag.Flag);
            Assert.IsFalse(NarrativeFlags.Get(NarrativeFlags.SawOccupiedCell), "Nothing is remembered before looking.");
            yield return WalkTo(point.transform.position.x + 0.3f);
            yield return Tap(keyboard.eKey);
            yield return WaitRealUntil(() => point.IsObserving, 2f);
            Assert.IsTrue(point.IsObserving, $"E looks into the lit cell. At {player.transform.position}");
            yield return WaitReal(0.3f);
            Assert.IsTrue(NarrativeFlags.Get(NarrativeFlags.SawOccupiedCell), "Seeing the occupant is remembered.");
            yield return Tap(keyboard.eKey);
            yield return WaitRealUntil(() => !point.IsObserving, 2f);
            Assert.IsFalse(point.IsObserving, "E returns.");
        }

        //==================== LEVEL 6 =====================
        [UnityTest]
        public IEnumerator Level06_DisplacingTheThreeAnchors_ShutsTheCoreDown_ThenTheExitOpens()
        {
            yield return Load(Level06);
            CoreShutdown core = Object.FindAnyObjectByType<CoreShutdown>(FindObjectsInactive.Include);
            Assert.AreEqual(3, core.AnchorCount);
            AccessDoor door = ExitDoorOf(core);
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The chamber is sealed while the core runs.");
            var anchors = new System.Collections.Generic.List<CoreAnchor>(Object.FindObjectsByType<CoreAnchor>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            anchors.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            Vector3 origin = core.GetComponentInParent<GeneratedRoom>(true).transform.position;

            // A: through the floor-to-ceiling glass. B: from the floor up onto the plinth. C: along the ledge from the lift side.
            Vector3[] standAt = { origin + new Vector3(12.8f, 1.1f, 0f), origin + new Vector3(24.5f, 1.1f, 0f), origin + new Vector3(51.4f, 11.1f, 0f) };
            for (int i = 0; i < 3; i++)
            {
                Teleport(standAt[i]);
                yield return WaitReal(0.6f);
                yield return SwapWith(anchors[i].Anchor);
                Assert.AreEqual(SwapRejection.None, ability.LastResult, $"Anchor {i + 1} can be swapped from where it is approached. At {player.transform.position}");
                yield return WaitReal(0.2f);
                Assert.IsTrue(anchors[i].Released, $"Swapping anchor {i + 1} out of its cradle displaces it. Anchor at {anchors[i].Anchor.Center}");
                if (i < 2)
                {
                    Assert.AreEqual("Running", core.Stage, "The core keeps running until every anchor is out.");
                    Assert.AreEqual(AccessDoor.DoorState.Closed, door.State);
                }
            }

            yield return WaitRealUntil(() => core.Stage != "Running", 2f);
            Assert.IsTrue(FacilityUI.Current.IsCutscene && GameplayHold.Active, "Control is held while the core goes down.");
            yield return WaitRealUntil(() => core.IsDown, 10f);
            Assert.IsTrue(core.IsDown, $"The shutdown finishes. Stage {core.Stage}");
            yield return WaitRealUntil(() => door.State == AccessDoor.DoorState.Open, 4f);
            Assert.AreEqual(AccessDoor.DoorState.Open, door.State, "The sealed exit opens.");
            Assert.IsFalse(GameplayHold.Active, "Control comes back.");
            Assert.IsFalse(FacilityUI.Current.IsCutscene);
        }

        //==================== LEVEL 7 =====================
        [UnityTest]
        public IEnumerator Level07_TheLeapIntoDaylight_IsSlowedOnTheFirstTry_AndTimeComesBack()
        {
            yield return Load(Level07);
            SlowMotionMoment moment = Object.FindAnyObjectByType<SlowMotionMoment>(FindObjectsInactive.Include);
            Bounds zone = moment.GetComponent<BoxCollider>().bounds;
            float startX = zone.min.x - 7f;
            float floor = FloorBelow(startX, zone.max.y + 3f);
            Assert.IsFalse(float.IsNaN(floor), "There is floor to run along before the leap.");
            Teleport(new Vector3(startX, floor + 1.1f, 0f));
            yield return WaitReal(0.3f);
            float edge = zone.center.x;
            yield return HoldRun();
            yield return WaitRealUntil(() => X >= edge - 0.6f, 4f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => SlowMotionMoment.AnyActive, 2f);
            Assert.IsTrue(SlowMotionMoment.AnyActive, $"Jumping from the edge at a run starts the moment. At {player.transform.position}; {Describe()}");
            yield return WaitReal(0.3f);
            Assert.Less(Time.timeScale, 0.6f, "Time slows over the gap.");
            yield return WaitRealUntil(() => !SlowMotionMoment.AnyActive, 6f);
            yield return ReleaseAll();
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time comes back.");
            Assert.AreEqual(0.02f, Time.fixedDeltaTime, 0.0001f, "The physics step comes back.");
            Assert.Greater(X, edge + 4.6f, $"The leap clears the gap at a run. At {player.transform.position}");
            Assert.Greater(player.transform.position.y, floor - 0.2f, $"It lands on the far side, not in the gap. At {player.transform.position}");
        }

        //==================== PLAYER SOUNDS =====================
        [UnityTest]
        public IEnumerator PlayerSounds_StepsFollowTheFeet_WalkThenRun_EveryJumpGrunts_WithoutRepeating_AndSlidesScuff()
        {
            yield return Load(Level02);
            Vector3 start = player.transform.position;
            PlayerSounds sounds = player.GetComponentInChildren<PlayerSounds>();
            Assert.NotNull(sounds, "The player prefab carries its sounds.");

            // Walking: steps at the animation's rhythm, from the walking set.
            int before = sounds.StepsPlayed;
            Press(keyboard.dKey);
            yield return WaitReal(0.4f);
            int walkStart = sounds.StepsPlayed;
            yield return WaitReal(1.2f);
            float walkRate = (sounds.StepsPlayed - walkStart) / 1.2f;
            string walkClip = sounds.LastClip != null ? sounds.LastClip.name : "none";

            // Running (Shift held): the running set.
            Press(keyboard.leftShiftKey);
            yield return WaitReal(0.4f);
            int runStart = sounds.StepsPlayed;
            yield return WaitReal(1.0f);
            float runRate = (sounds.StepsPlayed - runStart) / 1.0f;
            string runClip = sounds.LastClip != null ? sounds.LastClip.name : "none";
            yield return ReleaseAll();

            Assert.Greater(sounds.StepsPlayed, before + 4, "Moving makes steps.");
            Assert.That(walkRate, Is.InRange(1.2f, 6f), $"Walking steps come at a footstep rhythm, {walkRate:0.0} per second.");
            Assert.That(runRate, Is.InRange(1.5f, 7f), $"Running steps come at a footstep rhythm, {runRate:0.0} per second.");
            StringAssert.StartsWith("FS_Walk", walkClip, "Moving normally uses the walking steps.");
            StringAssert.StartsWith("FS_Run", runClip, "Holding run uses the running steps.");

            // Standing still: silence.
            yield return WaitReal(0.8f);
            int still = sounds.StepsPlayed;
            yield return WaitReal(1f);
            Assert.AreEqual(still, sounds.StepsPlayed, "Standing still makes no steps.");

            // Jumping: a grunt every time, one of the four, never the same twice in a row.
            var heard = new System.Collections.Generic.List<string>();
            for (int jump = 0; jump < 6; jump++)
            {
                int jumps = sounds.JumpsPlayed;
                yield return Tap(keyboard.wKey);
                yield return WaitRealUntil(() => sounds.JumpsPlayed > jumps, 1f);
                Assert.AreEqual(jumps + 1, sounds.JumpsPlayed, $"Jump {jump + 1} grunts.");
                heard.Add(sounds.LastClip.name);
                yield return WaitRealUntil(() => player.IsGrounded, 2f);
                yield return WaitReal(0.3f);
            }

            for (int i = 0; i < heard.Count; i++)
            {
                StringAssert.StartsWith("VOC_Jump", heard[i]);
                if (i > 0)
                {
                    Assert.AreNotEqual(heard[i - 1], heard[i], $"Two jumps in a row never use the same grunt: {string.Join(", ", heard)}");
                }
            }

            Assert.GreaterOrEqual(new System.Collections.Generic.HashSet<string>(heard).Count, 3, $"The grunts vary: {string.Join(", ", heard)}");
            Assert.Greater(sounds.LandingsPlayed, 0, "Landing from a jump makes a landing step.");

            // Sliding: a concrete scuff as the slide starts, gone soon after the slide ends.
            Teleport(start);
            yield return WaitReal(0.4f);
            yield return HoldRun();
            yield return WaitReal(0.8f);
            int slides = sounds.SlidesPlayed;
            yield return Tap(keyboard.sKey);
            yield return WaitRealUntil(() => sounds.SlidesPlayed > slides, 1f);
            Assert.AreEqual(slides + 1, sounds.SlidesPlayed, $"Sliding plays a scuff. {Describe()}");
            StringAssert.StartsWith("SFX_Slide", sounds.LastClip.name);
            Assert.IsTrue(sounds.IsSlideSounding, "The scuff sounds during the slide.");
            yield return WaitRealUntil(() => !player.IsSliding, 3f);
            yield return ReleaseAll();
            yield return WaitReal(1.2f);
            Assert.IsFalse(sounds.IsSlideSounding, "The scuff is over soon after the slide ends.");
        }

        //==================== LEVEL 8 =====================
        [UnityTest]
        public IEnumerator Level08_DroneStrike_TheRunnerIsHitAndFalls_ThenTheEndingTitle()
        {
            yield return Load(Level08);
            DroneStrikeSequence strike = Object.FindAnyObjectByType<DroneStrikeSequence>(FindObjectsInactive.Include);
            Animator animator = player.GetComponentInChildren<Animator>();
            Assert.IsFalse(animator.GetCurrentAnimatorStateInfo(0).IsName("Knockdown"), "Nothing falls before the end.");
            Teleport(strike.transform.position + new Vector3(0f, -1.9f, 0f));
            yield return WaitRealUntil(() => strike.Started, 2f);
            Assert.IsTrue(strike.Started, "Reaching the end of the walkway starts the cutscene.");
            Assert.IsTrue(FacilityUI.Current.IsCutscene && GameplayHold.Active, "Control is taken.");
            float startX = X;
            yield return WaitRealUntil(() => strike.Stage == "Struck", 5f);
            Assert.AreEqual("Struck", strike.Stage);
            Assert.Greater(X, startX + 10f, $"The protagonist kept running until the strike. From {startX} to {X}");
            yield return WaitReal(0.3f);
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Knockdown") || animator.GetNextAnimatorStateInfo(0).IsName("Knockdown"), "The strike plays the fall.");
            yield return WaitRealUntil(() => FacilityUI.Current.MessageText == "THE SPACE BETWEEN", 12f);
            Assert.AreEqual("THE SPACE BETWEEN", FacilityUI.Current.MessageText, "The ending follows the fall.");
            Assert.IsTrue(FacilityUI.Current.IsEnding);
        }
    }
}
