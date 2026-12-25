using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        private const string LevelGallery = "L04_DisplacementGallery";
        private const string Level04 = "L04_ContainmentWing";
        private const string LevelAnnex = "L05_LockdownAnnex";
        private const string Level05 = "L05_ContainmentBreach";
        private const string Level06 = "L06_CentralCore";
        private const string Level07 = "L07_Ascent";
        private const string Level08 = "L08_Exterior";

        // Each level, the one after it, its loading line, and whether the change is the pale (daylight) one.
        private static readonly (string scene, string next, string message, bool bright)[] Chain =
        {
            (Level01, Level02, "ACCESSING SECTOR", false),
            (Level02, Level03, "ACCESSING SECTOR", false),
            (Level03, LevelGallery, "WHAT IS GOING ON?", false),
            (LevelGallery, LevelAnnex, "ACCESSING SECTOR", false),
            (LevelAnnex, Level06, "ACCESSING SECTOR", false),
            (Level06, Level07, "", false),
            (Level07, Level08, "", false),   // Dark since 21 Dec: it is night outside Level 7's door and in Level 8.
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
            GameSettings.UseBuiltInJumpKey();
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
            yield return LoadByName(scene);
            restPlaces.Clear();
            foreach (Swappable box in Object.FindObjectsByType<Swappable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                restPlaces[box] = box.transform.localPosition;
            }

            yield return null;
            Gather();
            yield return WaitReal(0.5f);
            yield return WaitForTheWalkIn();
        }

        // Levels left out of the active build profile cannot be loaded by name in Play Mode; in the Editor they are loaded
        // from their asset instead, so every level stays testable whichever levels the build includes.
        private static AsyncOperation LoadByName(string scene)
        {
#if UNITY_EDITOR
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets(scene + " t:Scene"))
                {
                    string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                    if (System.IO.Path.GetFileNameWithoutExtension(path) == scene)
                    {
                        return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
                    }
                }
            }
#endif
            return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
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
            // A frame apart: two releases in one frame can leave the first key held.
            Release(keyboard.leftShiftKey);
            yield return null;
            Release(keyboard.dKey);
            yield return null;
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
            for (int n = 1; n <= 4; n++)
            {
                Assert.AreEqual(0, ClimbSpikes(n).Hits, $"The wall jump at obstruction {n} clears its spikes.");
            }

            Assert.GreaterOrEqual(ascent.ExitY, 100f, "A long climb: the platform is over 100 m up.");
            Debug.Log($"[Sector Pursuit] climb: {Time.realtimeSinceStartup - contactAt:F1} s from the first contact to the platform, slow motion {slowSeconds:F2} s, camera pulse {closest:F1} to {furthest:F1}, drone glimpsed {droneSeen}, sections recycled {backdrop.Recycled}.");
        }

        // The spikes on the climb's nth obstruction. Odd ones are on Wall A (the first wall), even ones on Wall B.
        private static TraversalHazard ClimbSpikes(int n)
        {
            return FindNamed($"Wall Run Spikes {n} (on Wall {(n % 2 == 0 ? "B" : "A")})").GetComponentInChildren<TraversalHazard>(true);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator SectorPursuit_RunningOnIntoTheSpikes_StartsTheClimbAgain_WithItsSlowMotion()
        {
            yield return Load(Level01);
            yield return WaitForTheGate();
            WallRunAscent ascent = Object.FindAnyObjectByType<WallRunAscent>(FindObjectsInactive.Include);
            RoomReset shaft = ResetOf("Room 3 Vertical Escape (assembled)");
            for (int n = 1; n <= 4; n++)
            {
                Assert.AreSame(shaft, ClimbSpikes(n).Room, $"Spikes {n} send the player back to the start of the climb.");
            }

            TeleportToFeet(Marker("Recovery Start"));
            yield return WaitReal(0.5f);
            foreach (SecurityDrone drone in Drones())
            {
                drone.PlaceBehindPlayer(12f);
            }

            // Missing the first wall jump: the run goes on up the wall, into the spikes.
            yield return HoldRun();
            yield return WaitRealUntil(() => ClimbSpikes(1).Hits > 0, 20f);
            float touchedAt = player.transform.position.y;
            yield return ReleaseAll();
            Assert.Greater(ClimbSpikes(1).Hits, 0, $"Running on up the wall touches the spikes. At {player.transform.position}, {ascent.State}");
            Assert.Greater(touchedAt, 19f, "Up at the obstruction, not at the foot of the wall.");
            yield return WaitForTheReturnTo(shaft, 8f, " after the spikes");
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning, 8f);
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time after the restart.");
            Assert.AreEqual(0, ascent.Falls, "One restart, not a restart and a fall.");
            foreach (SecurityDrone drone in Drones())
            {
                drone.PlaceBehindPlayer(12f);
            }

            // The next attempt has its slow motion again.
            yield return HoldRun();
            yield return WaitRealUntil(() => player.IsWallRunning && Time.timeScale > 0f && Time.timeScale < 0.6f, 12f);
            Assert.IsTrue(player.IsWallRunning && Time.timeScale < 0.6f, $"The next first contact is slowed again. At {player.transform.position}, time {Time.timeScale}, {ascent.State}");
            yield return ReleaseAll();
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

            // Letting go of the direction leaves the wall (letting go of run alone drags the player down it, still on it).
            // (A frame apart: two releases in one frame leave the first key held.)
            Release(keyboard.dKey);
            yield return null;
            Release(keyboard.leftShiftKey);
            yield return null;
            Assert.IsFalse(keyboard.dKey.isPressed || keyboard.leftShiftKey.isPressed, "Both keys are up.");
            yield return WaitRealUntil(() => ascent.State == WallRunAscent.AscentState.Frozen, 10f);
            Assert.AreEqual(WallRunAscent.AscentState.Frozen, ascent.State, $"Letting go and falling starts the recovery. At {player.transform.position}, {Describe()}, run {player.RunAction.IsPressed()}, shift {keyboard.leftShiftKey.isPressed}, wall {player.IsWallRunning}");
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
            Assert.AreEqual(WallRunAscent.AscentState.Frozen, ascent.State, "Only Run plus the direction resume it.");
            Press(keyboard.dKey);
            yield return WaitReal(0.3f);
            Assert.AreEqual(WallRunAscent.AscentState.Frozen, ascent.State, "D alone does not.");

            Press(keyboard.leftShiftKey);
            yield return WaitRealUntil(() => ascent.State != WallRunAscent.AscentState.Frozen, 2f);
            Assert.AreEqual(1f, Time.timeScale, "Holding Run and D resumes at normal speed.");
            yield return WaitRealUntil(() => player.IsWallRunning, 3f);
            Assert.IsTrue(player.IsWallRunning, $"The climb starts again on real contact. At {player.transform.position}");
            yield return ReleaseAll();
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator SectorPursuit_EveryAttemptAtTheClimb_HasItsSlowMotion_AfterAFallAndAfterACatch()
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

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                yield return HoldRun();
                yield return WaitRealUntil(() => player.IsWallRunning && Time.timeScale > 0f && Time.timeScale < 0.6f, 12f);
                Assert.IsTrue(player.IsWallRunning && Time.timeScale < 0.6f, $"Attempt {attempt}: the first contact with the wall is slowed. At {player.transform.position}, time {Time.timeScale}, {ascent.State}");
                yield return WaitRealUntil(() => !SlowMotionMoment.AnyActive, 5f);
                yield return WaitRealUntil(() => guide.CurrentHint == "Wall Jump" && Time.timeScale < 0.6f, 14f);
                Assert.AreEqual("Wall Jump", guide.CurrentHint, $"Attempt {attempt}: the wall jump prompt. At {player.transform.position}, {ascent.State}");
                Assert.IsTrue(SlowMotionMoment.AnyActive && Time.timeScale < 0.6f, $"Attempt {attempt}: the jump is slowed. Time {Time.timeScale}");
                if (attempt == 3)
                {
                    break;
                }

                if (attempt == 1)
                {
                    // Letting go: a fall, and the recovery.
                    yield return ReleaseAll();
                    yield return WaitRealUntil(() => ascent.State == WallRunAscent.AscentState.Frozen, 12f);
                    Assert.AreEqual(WallRunAscent.AscentState.Frozen, ascent.State, "The fall freezes at the start of the climb.");
                }
                else
                {
                    // Dragged back down the wall, into the drones: contact is enough.
                    foreach (SecurityDrone drone in Drones())
                    {
                        drone.PlaceBehindPlayer(5f);
                    }

                    Release(keyboard.leftShiftKey);
                    yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 12f);
                    Assert.IsTrue(FacilityUI.Current.IsReturning, $"On the wall, a drone's touch catches. At {player.transform.position}, gap {Drones()[0].Gap:F1}, {ascent.State}");
                    yield return WaitRealUntil(() => FacilityUI.Current.MessageText != null, 2f);
                    Assert.AreEqual("CONTAINED", FacilityUI.Current.MessageText);
                    yield return ReleaseAll();
                    yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning, 8f);
                    Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time after the restart.");
                    yield return WaitReal(0.5f);
                }
            }

            yield return ReleaseAll();
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator SectorPursuit_TheEndpoint_TakesControl_TheCameraStops_TheDronesFollowUp_CutsToBlack_ThenTheTransportComplex()
        {
            GameProgress.Clear();
            yield return Load(Level01);
            yield return WaitForTheGate();
            ScriptedRun end = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
            Assert.AreEqual(Level02, end.NextScene);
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
                Assert.AreEqual(SecurityDrone.DroneState.Holding, drone.State, "The drones, still after the protagonist, stop for the endpoint.");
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
            while (end.Stage == "Empty Corridor" && Time.realtimeSinceStartup - emptyAt < 6f)
            {
                if (!dronesSeen && System.Array.TrueForAll(drones, d => d.State == SecurityDrone.DroneState.Exiting && d.IsVisible()))
                {
                    dronesSeen = true;
                    seenAfter = Time.realtimeSinceStartup - emptyAt;
                }

                yield return null;
            }

            float emptyFor = Time.realtimeSinceStartup - emptyAt;
            Debug.Log($"[Measure] L01 endpoint: both drones in view after {seenAfter:F2} s, the empty shot lasts {emptyFor:F2} s");

            string where = "";
            foreach (SecurityDrone drone in drones)
            {
                where += $"{drone.name} {drone.State} at {drone.transform.position} (route {drone.RouteDistance:F1}); ";
            }

            Assert.IsTrue(dronesSeen, $"Both drones come up into the still view together before the cut. {where}camera at {view.transform.position}, view {view.ViewportToWorldPoint(new Vector3(0f, 0f, 41f))} to {view.ViewportToWorldPoint(new Vector3(1f, 1f, 41f))}");
            Assert.Less(emptyFor, 1.8f, "The cut follows soon after them.");
            Assert.AreEqual(0f, Vector3.Distance(cameraAt, view.transform.position), 0.01f, "The camera holds.");
            yield return WaitRealUntil(() => end.Stage == "Black", 4f);
            Assert.Greater(FacilityUI.Current.Darkness, 0.99f, "Cut to black.");
            Assert.Less(Time.realtimeSinceStartup - takenAt, 9f, "The whole endpoint is short (it was 13 s to the black).");
            yield return WaitRealUntil(() => FacilityUI.Current.LoadingVisible, 3f);
            Assert.AreEqual("ACCESSING SECTOR", FacilityUI.Current.LoadingMessage);
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level02, 15f);
            yield return WaitRealUntil(() => FacilityUI.Current != null && !FacilityUI.Current.LoadingVisible, 6f);
            Assert.AreEqual(Level02, SceneManager.GetActiveScene().name, "The next scene loads once.");
            Gather();
            yield return WaitReal(0.3f);
            Assert.AreEqual(1f, Time.timeScale, "Normal time.");
            foreach (SecurityDrone drone in Object.FindObjectsByType<SecurityDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.AreEqual(SecurityDrone.DroneState.Dormant, drone.State, "Nothing from the chase is left: the next scene's drones wait in their hatches.");
            }

            // The Transport Complex opens on the protagonist walking in, as a cutscene, then hands control back.
            WalkIn walkIn = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            Assert.NotNull(walkIn, "The next level opens on the walk in.");
            Assert.IsTrue(walkIn.Played && FacilityUI.Current.IsCutscene && GameplayHold.Active, $"Held while they walk in. Stage {walkIn.Stage}");
            Assert.AreEqual("CM Walk In (held)", ActiveCamera(), "The held camera frames the way in.");
            Assert.Less(X, walkIn.StopAt.position.x - 2f, $"Still on the way in. At {player.transform.position}");
            yield return WaitForTheWalkIn();
            Assert.AreEqual(walkIn.StopAt.position.x, X, 0.1f, "They stop where control comes back.");
            Assert.IsFalse(GameplayHold.Active || FacilityUI.Current.IsCutscene, "Control is back in the next level.");
            Assert.IsTrue(player.enabled);
            Assert.AreEqual(Level02, GameProgress.Scene);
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

            // The crawl started the moment the tank broke, in the black, so the light comes up on the protagonist already
            // dragging themselves out of the chamber, and nothing pops into view later.
            Animator body = player.GetComponentInChildren<Animator>();
            float crawlStartX = FindNamed("Crawl Start").transform.position.x;
            Assert.IsTrue(player.GetComponentInChildren<SkinnedMeshRenderer>().enabled, "The protagonist is in the chamber as the light comes up.");
            Assert.IsTrue(body.GetCurrentAnimatorStateInfo(0).IsName("Crawl") && body.speed == 1f, "Already crawling, not standing or still.");
            Assert.Greater(X, crawlStartX + 0.5f, "Crawling since the tank broke, in the dark.");
            Assert.Less(X, FindNamed("Stand Point").transform.position.x, "Still in the chamber's mouth.");
            float lyingY = player.transform.position.y;
            Assert.IsFalse(player.enabled, "No control before the awakening ends.");
            // The crawl out of the broken tank and the getting up now play on screen (Mixamo Crawling and Standing).
            Assert.IsTrue(opening.HasCrawlAnimation, "The Protagonist has the Crawl and GetUp states.");
            yield return WaitRealUntil(() => opening.Stage == "Crawl", 12f);
            Assert.AreEqual("Crawl", opening.Stage, "The protagonist crawls out, seen.");
            Assert.IsTrue(body.GetCurrentAnimatorStateInfo(0).IsName("Crawl") && body.speed == 1f, "The crawl clip plays on.");
            Assert.AreEqual(lyingY, player.transform.position.y, 0.01f, "The body does not rise while crawling.");
            yield return WaitRealUntil(() => opening.Stage == "Pause", 8f);
            Assert.AreEqual(0f, body.speed, "When the crawl ends the body rests still, instead of crawling on the spot.");
            yield return WaitRealUntil(() => opening.Stage == "Getting Up", 30f);
            Assert.AreEqual("Getting Up", opening.Stage, $"Then gets up. At {player.transform.position}");

            // Getting up plays to its end (it was cut two thirds of the way up, and the rest slid the body with no step).
            float risen = 0f;
            float upUntil = Time.realtimeSinceStartup + 7f;
            var joints = new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
            var before = new Vector3[joints.Length];
            float fastest = 0f;
            string fastestWas = "";
            float hipsHighest = 0f, hipsDrop = 0f, poseSeconds = 1f;
            int frame = 0;
            while (opening.Stage == "Getting Up" && Time.realtimeSinceStartup < upUntil)
            {
                // Read before this frame's animation: the pose shown last frame, which took last frame's time to get there.
                for (int i = 0; i < joints.Length; i++)
                {
                    Vector3 at = body.GetBoneTransform(joints[i]).position;
                    float speed = Vector3.Distance(at, before[i]) / Mathf.Max(poseSeconds, 1f / 60f);
                    if (frame > 1 && speed > fastest)
                    {
                        fastest = speed;
                        fastestWas = joints[i].ToString();
                    }

                    before[i] = at;
                }

                poseSeconds = Time.unscaledDeltaTime;
                hipsHighest = Mathf.Max(hipsHighest, before[0].y);
                hipsDrop = Mathf.Max(hipsDrop, hipsHighest - before[0].y);
                frame++;
                AnimatorStateInfo rising = body.GetCurrentAnimatorStateInfo(0);
                if (rising.IsName("GetUp"))
                {
                    risen = Mathf.Max(risen, rising.normalizedTime);
                }

                yield return null;
            }

            Assert.Greater(risen, 0.85f, "Getting up plays to its end before standing.");
            Assert.Less(fastest, 3f, $"No part of the body jumps while getting up from the crawl. Fastest: {fastestWas} at {fastest:F2} m/s");
            Assert.Less(hipsDrop, 0.06f, "The body rises all the way, with no hop on the way up.");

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

            float startX = X;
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

        private ContainmentBreachSequence Breach() => Object.FindAnyObjectByType<ContainmentBreachSequence>(FindObjectsInactive.Include);

        private static bool Humming(SecurityDrone drone)
        {
            AudioSource hum = drone.GetComponentInChildren<AudioSource>(true);
            return hum != null && hum.isPlaying;
        }

        [UnityTest]
        public IEnumerator Level05_TheDarkCorridor_OpensQuiet_ADistantDroneIsHeardNotSeen_ThenTheBreachDropsTheDrones()
        {
            yield return Load(Level05);
            ContainmentBreachSequence breach = Breach();
            ChaseTarget fragment = Object.FindAnyObjectByType<ChaseTarget>();
            Assert.Less(X, breach.DistantPassAt, $"The level opens in the dark corridor, before anything happens. At {player.transform.position}");
            Assert.AreEqual("Dark Corridor", breach.Stage);
            foreach (SecurityDrone drone in Drones())
            {
                Assert.AreEqual(SecurityDrone.DroneState.Dormant, drone.State, $"'{drone.name}' waits.");
                Assert.IsFalse(Humming(drone), $"Quiet: '{drone.name}' is silent.");
            }

            Assert.Greater(fragment.Lead, 14f, "The fragment is far ahead, out of reach.");
            Assert.AreEqual("waiting", fragment.State, "It waits until the player comes near.");

            // The distant pass: heard, behind the walls, and nothing else moves.
            yield return WalkTo(breach.DistantPassAt + 1.5f);
            SecurityDrone distant = breach.DistantDrone;
            Assert.IsTrue(breach.DistantSent, "Passing the spot sends the distant drone.");
            Assert.AreEqual(SecurityDrone.DroneState.Exiting, distant.State);
            Assert.IsTrue(Humming(distant), "Its hum is heard.");
            Assert.Greater(distant.transform.position.z, 10f, "It flies far behind the corridor.");
            Vector3 eye = Camera.main.transform.position;
            Assert.IsTrue(Physics.Linecast(eye, distant.transform.position, ~0, QueryTriggerInteraction.Ignore), "The corridor's walls hide it from view.");
            foreach (SecurityDrone drone in breach.ChaseDrones)
            {
                Assert.AreEqual(SecurityDrone.DroneState.Dormant, drone.State, "The chase drones still wait.");
            }

            yield return WaitRealUntil(() => distant.State == SecurityDrone.DroneState.Gone, 12f);
            Assert.AreEqual(SecurityDrone.DroneState.Gone, distant.State, "The distant drone flies on and is gone.");
            Assert.IsFalse(Humming(distant), "Its hum fades with it.");
            Assert.AreEqual("waiting", fragment.State, "Still nothing moves.");

            // The breach: the fragment bolts and the drones drop in behind.
            float fragmentStart = fragment.transform.position.x;
            yield return WalkTo(breach.BreachAt + 1f);
            Assert.IsTrue(breach.Breached, "Walking on starts the breach.");
            yield return WaitReal(0.4f);
            Assert.Greater(fragment.transform.position.x, fragmentStart + 1f, $"The fragment bolts. Lead {fragment.Lead:F1}");
            float[] startDistances = new float[breach.ChaseDrones.Length];
            for (int i = 0; i < breach.ChaseDrones.Length; i++)
            {
                SecurityDrone drone = breach.ChaseDrones[i];
                Assert.IsTrue(drone.State == SecurityDrone.DroneState.Searching || drone.State == SecurityDrone.DroneState.Pursuing, $"'{drone.name}' hunts: {drone.State}");
                Assert.IsTrue(Humming(drone), $"'{drone.name}' hums.");
                Assert.Less(drone.transform.position.x, X, $"'{drone.name}' comes from behind.");
                startDistances[i] = drone.RouteDistance;
            }

            yield return HoldRun();
            yield return WaitReal(2.5f);
            yield return ReleaseAll();
            for (int i = 0; i < breach.ChaseDrones.Length; i++)
            {
                SecurityDrone drone = breach.ChaseDrones[i];
                Assert.Greater(drone.RouteDistance, startDistances[i] + 3f, $"'{drone.name}' follows the player down the corridor.");
                Assert.Less(drone.transform.position.x, X, $"'{drone.name}' stays behind a running player.");
            }
        }

        [UnityTest]
        public IEnumerator Level05_TheGallerySearch_TheDronesOvershoot_TheLandingHides_BeingSeenIsContained_WaitingThemOutSendsThemAway()
        {
            yield return Load(Level05);
            DroneSearchBeat search = Object.FindAnyObjectByType<DroneSearchBeat>(FindObjectsInactive.Include);
            float floor = FloorBelow(search.StartAt + 0.6f, 25f);
            Bounds cover = FindNamed("Service Landing (cover)").GetComponent<Collider>().bounds;
            Assert.AreEqual(16f, floor, 0.1f, "The gallery floor.");
            Assert.Less(cover.min.y - floor, 2.6f, "The landing is low enough to hide under...");
            Assert.Greater(cover.min.y - floor, 2.2f, "...and high enough to stand under.");

            // The drones overshoot: from behind, they fly on past the player, ahead, to search.
            TeleportToFeet(new Vector3(search.StartAt + 0.4f, floor, 0f));
            yield return WaitRealUntil(() => search.Stage == "Overshoot", 2f);
            Assert.AreEqual("Overshoot", search.Stage, "Coming out of the shaft starts the search.");
            foreach (SecurityDrone drone in search.Drones)
            {
                Assert.Less(drone.transform.position.x, X, $"'{drone.name}' comes from behind.");
            }

            yield return WaitRealUntil(() => search.Stage == "Searching", 4f);
            Assert.AreEqual("Searching", search.Stage);
            foreach (SecurityDrone drone in search.Drones)
            {
                Assert.AreEqual(SecurityDrone.DroneState.Scripted, drone.State, $"The search moves '{drone.name}'.");
                Assert.Greater(drone.transform.position.x, X, $"'{drone.name}' has flown on past the player.");
                Assert.IsTrue(Humming(drone), $"'{drone.name}' is heard searching.");
            }

            // Out in the open, the lights find the player before the search is over: CONTAINED, and the search starts over.
            yield return WaitRealUntil(() => search.Spotted > 0, search.SearchSeconds);
            Assert.AreEqual(1, search.Spotted, $"Out in the open the player is spotted. Stage {search.Stage}, unseen {search.UnseenSeconds:F1}, at {player.transform.position}");
            yield return WaitRealUntil(() => FacilityUI.Current.MessageText == "CONTAINED", 4f);
            Assert.AreEqual("CONTAINED", FacilityUI.Current.MessageText, "Being found is a capture.");
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning, 8f);
            yield return WaitReal(0.2f);
            Assert.Less(X, cover.center.x, $"The player is back at the gallery's start. At {player.transform.position}");
            Assert.AreEqual("Searching", search.Stage, "The drones search again.");

            // Under the landing, the lights sweep but never find the player, and waiting them out sends them away for good.
            TeleportToFeet(new Vector3(cover.center.x, floor, 0f));
            Vector3 firstLook = search.Drones[0].SearchLight.transform.forward;
            float largestTurn = 0f;
            bool inLight = false;
            float started = Time.realtimeSinceStartup;
            while (!search.IsDone && Time.realtimeSinceStartup - started < search.SearchSeconds + 10f)
            {
                if (search.Stage == "Searching")
                {
                    inLight |= search.PlayerInLight;
                    largestTurn = Mathf.Max(largestTurn, Vector3.Angle(firstLook, search.Drones[0].SearchLight.transform.forward));
                }

                yield return null;
            }

            Assert.IsFalse(inLight, "Under the landing no light finds the player.");
            Assert.Greater(largestTurn, 20f, "The lights sweep the floor.");
            Assert.IsTrue(search.IsDone, $"Unseen long enough, the drones give up. Stage {search.Stage}, unseen {search.UnseenSeconds:F1}");
            Assert.AreEqual(1, search.Spotted, "Not seen again while waiting.");
            foreach (SecurityDrone drone in search.Drones)
            {
                Assert.AreEqual(SecurityDrone.DroneState.Gone, drone.State, $"'{drone.name}' is gone.");
                Assert.IsFalse(Humming(drone), $"'{drone.name}' is silent.");
                Assert.Greater(drone.transform.position.z, 6f, $"'{drone.name}' left through the gallery, behind the wall.");
            }
        }

        [UnityTest]
        public IEnumerator Level05_TheFragment_TrappedAtTheSealedDoor_TheCameraHoldsOnIt_DronesPassBehind_ThenTheCatchEndsTheLevel()
        {
            yield return Load(Level05);
            ContainmentBreachSequence breach = Breach();
            ChaseTarget fragment = Object.FindAnyObjectByType<ChaseTarget>();
            LevelExit exit = Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include);
            Assert.AreEqual(Level06, exit.NextScene);
            Assert.IsFalse(exit.gameObject.activeInHierarchy, "The way out only opens with the catch.");

            // The last room from its start: the fragment runs ahead to the sealed door and is trapped there.
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            RoomReset lastRoom = session.Sections[session.Sections.Count - 1];
            ShowAllRooms();
            lastRoom.ResetRoom();
            yield return WaitReal(0.3f);
            Assert.IsTrue(lastRoom.Area.Contains(fragment.transform.position), $"The fragment is back in the last room. At {fragment.transform.position}");
            float floor = FloorBelow(lastRoom.Area.max.x - 10f, 30f);
            TeleportToFeet(new Vector3(244.5f, floor, 0f));
            yield return WaitReal(3f);
            Assert.Greater(fragment.transform.position.x, 255f, $"It runs on toward the sealed door. At {fragment.transform.position}");
            Assert.IsFalse(breach.Held, "No hold from far off.");

            // Past the slide hood, close to it: it is trapped at the door, control is taken and the camera holds on it.
            TeleportToFeet(new Vector3(254.1f, floor, 0f));
            yield return WaitRealUntil(() => fragment.IsTrapped, 4f);
            Assert.IsTrue(fragment.IsTrapped, $"It reaches the sealed door and can go no further. At {fragment.transform.position}");
            yield return WaitRealUntil(() => breach.Held, 2f);
            Assert.IsTrue(breach.Held, "Coming close to the trapped fragment starts the hold.");
            yield return null;
            Assert.IsTrue(FacilityUI.Current.IsCutscene, "Letterbox.");
            Assert.IsTrue(player.ControlLocked, "Control is taken.");
            float heldX = X;
            Press(keyboard.dKey);
            float closestPass = float.PositiveInfinity;
            bool passedBehind = false;
            bool fragmentFramed = false;
            float started = Time.realtimeSinceStartup;
            while (FacilityUI.Current.IsCutscene && Time.realtimeSinceStartup - started < breach.HoldSeconds + 2f)
            {
                foreach (SecurityDrone drone in breach.GalleryDrones)
                {
                    float along = Mathf.Abs(drone.transform.position.x - fragment.transform.position.x);
                    closestPass = Mathf.Min(closestPass, along);
                    passedBehind |= along < 3f && drone.transform.position.z > fragment.transform.position.z + 2f && Humming(drone);
                }

                if (ActiveCamera() == breach.HoldCamera.Name && Time.realtimeSinceStartup - started > 1.5f)
                {
                    Vector3 v = Camera.main.WorldToViewportPoint(fragment.transform.position);
                    fragmentFramed |= v.z > 0f && v.x > 0.2f && v.x < 0.8f && v.y > 0.15f && v.y < 0.85f;
                }

                Assert.AreEqual(heldX, X, 0.2f, "The player stays put during the hold.");
                yield return null;
            }

            float heldFor = Time.realtimeSinceStartup - started;
            Assert.IsFalse(FacilityUI.Current.IsCutscene, "The hold ends.");
            Assert.AreEqual(breach.HoldSeconds, heldFor, 0.6f, "It lasts its few seconds.");
            Assert.IsTrue(fragmentFramed, "The close camera holds the fragment in frame.");
            Assert.IsTrue(passedBehind, $"The drones' lights pass behind the fragment. Closest {closestPass:F1}");
            Assert.IsFalse(player.ControlLocked, "Control comes back.");

            // The catch ends the level after its pause.
            yield return WaitRealUntil(() => breach.Caught, 4f);
            Release(keyboard.dKey);
            Assert.IsTrue(breach.Caught, $"Walking on, the player catches it. At {player.transform.position}, fragment {fragment.transform.position}");
            Assert.IsTrue(exit.gameObject.activeInHierarchy, "The catch opens the way out.");
            yield return WaitRealUntil(() => exit.Used, 4f);
            Assert.IsTrue(exit.Used, "The exit fires after its pause.");
            Assert.AreEqual("WHO WAS I?", exit.LoadingMessage);
            yield return WaitRealUntil(() => FacilityUI.Current.LoadingVisible, 1f);
            Assert.IsTrue(FacilityUI.Current.LoadingVisible, "The loading screen comes up.");
            if (!Application.CanStreamedLevelBeLoaded(Level06))
            {
                // A build profile without the Central Core: the way out leads back to the main menu instead.
                Debug.Log($"{Level06} is not in the active build profile, so the exit falls back to the main menu.");
                yield break;
            }

            Assert.AreEqual("WHO WAS I?", FacilityUI.Current.LoadingMessage);
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level06, 15f);
            yield return WaitRealUntil(() => FacilityUI.Current != null && !FacilityUI.Current.LoadingVisible, 6f);
            Assert.AreEqual(Level06, SceneManager.GetActiveScene().name);
            // The Central Core opens on the walk through its gate: play stays on hold until that is over, then comes back.
            yield return WaitForTheWalkIn();
            yield return WaitRealUntil(() => !GameplayHold.Active, 3f);
            Assert.IsFalse(GameplayHold.Active, "Control comes back in the Central Core.");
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
                    Assert.AreEqual(link.bright, exit.BrightTransition, $"{link.scene}: the loading screen is the usual dark one.");
                }
                Assert.Greater(rooms.Length, 2, $"{link.scene} is built from generated rooms.");
            }
        }

        //==================== LEVEL 2: INDUSTRIAL TRANSPORTATION COMPLEX =====================
        private static Bounds BoundsOf(string name)
        {
            GameObject found = FindNamed(name);
            Assert.NotNull(found, $"The scene has '{name}'.");
            return found.GetComponent<Renderer>().bounds;
        }

        private static RoomReset ResetOf(string part)
        {
            GameObject found = FindNamed(part);
            Assert.NotNull(found, $"The scene has '{part}'.");
            RoomReset reset = found.GetComponentInChildren<RoomReset>(true);
            Assert.NotNull(reset, $"'{part}' has a checkpoint.");
            return reset;
        }

        // Waits for a failure's "position lost" return to put the player back at a checkpoint's entry: at its x and standing
        // at its height, so an entry left inside a pit or under a floor fails here (the span's did, until 14 Dec).
        private IEnumerator WaitForTheReturnTo(RoomReset reset, float limitSeconds, string after = "")
        {
            Vector3 entry = reset.transform.Find("Entry Point").position;
            yield return WaitRealUntil(() => Mathf.Abs(X - entry.x) < 1f && Mathf.Abs(player.transform.position.y - 0.97f - entry.y) < 0.6f && player.IsGrounded && !player.ControlLocked, limitSeconds);
            Assert.AreEqual(entry.x, X, 1f, $"Back at the start of the section{after}. At {player.transform.position}");
            Assert.AreEqual(entry.y, player.transform.position.y - 0.97f, 0.6f, $"Standing at the entry's height, not below it. At {player.transform.position}");
            Assert.IsTrue(player.IsGrounded, $"On the floor at the entry. At {player.transform.position}");
        }

        // What a restart has to put back, in words: every door, panel and camera of the scene, and the room's own crates.
        private static Dictionary<string, string> PuzzleState(RoomReset room)
        {
            var state = new Dictionary<string, string>();
            foreach (AccessDoor door in Object.FindObjectsByType<AccessDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                state[$"door '{door.name}' {door.GetInstanceID()}"] = (door.IsLocked ? "locked" : "unlocked") + (door.IsLockedDown ? string.Empty : $" {door.State}");
            }

            foreach (ControlPanel panel in Object.FindObjectsByType<ControlPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                state[$"panel '{panel.name}' {panel.GetInstanceID()}"] = panel.IsOn ? "on" : "off";
            }

            foreach (SecurityCamera camera in Object.FindObjectsByType<SecurityCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                state[$"camera '{camera.name}' {camera.GetInstanceID()}"] = camera.IsActive ? "watching" : "switched off";
            }

            foreach (Swappable crate in Object.FindObjectsByType<Swappable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (crate.GetComponent<PlaceholderPlayerController>() == null && RoomReset.FindOwner(crate.transform.position) == room)
                {
                    state[$"crate '{crate.name}' {crate.GetInstanceID()}"] = crate.transform.position.ToString("F1");
                }
            }

            return state;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EveryPuzzleRoom_RestartedOverAndOver_InTheMiddleOfEverything_IsWholeAgain()
        {
            var problems = new List<string>();
            int pressed = 0, moved = 0, rooms = 0;
            foreach (string scene in new[] { Level02, Level03, LevelGallery, LevelAnnex, Level06 })
            {
                yield return Load(scene);
                yield return WaitForTheGate();
                yield return WaitForTheLanding();
                PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
                foreach (RoomReset room in session.Sections)
                {
                    ShowAllRooms();
                    var panels = new List<ControlPanel>();
                    foreach (ControlPanel panel in Object.FindObjectsByType<ControlPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (RoomReset.FindOwner(panel.transform.position) == room && panel.isActiveAndEnabled)
                        {
                            panels.Add(panel);
                        }
                    }

                    var crates = new List<Swappable>();
                    foreach (Swappable crate in Object.FindObjectsByType<Swappable>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (RoomReset.FindOwner(crate.transform.position) == room)
                        {
                            crates.Add(crate);
                        }
                    }

                    if (panels.Count + crates.Count == 0)
                    {
                        continue;
                    }

                    rooms++;
                    room.ResetRoom();
                    yield return WaitReal(1.5f);
                    Dictionary<string, string> whole = PuzzleState(room);
                    for (int round = 1; round <= 3; round++)
                    {
                        foreach (ControlPanel panel in panels)
                        {
                            panel.SetOn(true);
                            pressed++;
                        }

                        foreach (Swappable crate in crates)
                        {
                            crate.MoveTo(crate.transform.position + new Vector3(0.4f, 1.2f, 0f));
                            moved++;
                        }

                        // Doors on their way, delayed openings still to come: the restart cuts into all of it.
                        yield return WaitReal(0.25f * round);
                        room.ResetRoom();
                        yield return WaitReal(2f);
                        Dictionary<string, string> now = PuzzleState(room);
                        foreach (KeyValuePair<string, string> part in whole)
                        {
                            if (!now.TryGetValue(part.Key, out string is_) || is_ != part.Value)
                            {
                                problems.Add($"{scene}, {room.name}, restart {round}: {part.Key} was {part.Value}, is {is_ ?? "gone from the room"}");
                            }
                        }
                    }
                }
            }

            Debug.Log($"[Measure] restarts: {rooms} rooms, {pressed} panels pressed, {moved} crates moved, {problems.Count} parts not back");
            Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
            Assert.Greater(rooms, 8, "The puzzle rooms were found.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level02_EveryCheckpoint_ReturnsThePlayerToAFloor_AndNoControlPromptsShow()
        {
            yield return Load(Level02);

            // Every Room Reset's entry is inside its own room, and the player put there stands on its floor (rooms far from
            // the player are switched off, so each entry is visited in turn). The inverted section has checkpoints and a test
            // of its own.
            var resets = new List<RoomReset>(Object.FindObjectsByType<RoomReset>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            resets.RemoveAll(r => r.GetComponentInParent<InvertedSideQuest>(true) != null);
            resets.Sort((a, b) => a.transform.Find("Entry Point").position.x.CompareTo(b.transform.Find("Entry Point").position.x));
            Assert.AreEqual(9, resets.Count, "A checkpoint for each of the nine parts.");
            foreach (RoomReset reset in resets)
            {
                string part = reset.transform.parent.name + "/" + reset.name;
                Vector3 entry = reset.transform.Find("Entry Point").position;
                TeleportToFeet(entry + Vector3.up * 0.05f);
                yield return WaitReal(0.6f);
                Assert.IsTrue(reset.Area.Contains(entry + Vector3.up), $"'{part}': the entry {entry} is inside its room (area {reset.Area}).");
                Assert.IsTrue(player.IsGrounded, $"'{part}': standing at the entry {entry}. At {player.transform.position}");
                Assert.AreEqual(entry.y, player.transform.position.y - 0.97f, 0.3f, $"'{part}': on the floor at the entry, not under it. At {player.transform.position}");
                Assert.AreEqual(entry.x, X, 0.5f, $"'{part}': nothing at the entry pushes the player away. At {player.transform.position}");
            }

            Assert.IsNull(Object.FindAnyObjectByType<TutorialGuide>(), "No control prompts in L02: running, jumping, sliding and wall jumps are taught in L00 and L01.");        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Level02_TransitEntrance_TheDoorClosesBehind_TheHallWidensTheView_ACarriageRuns_TheSmallGapIsCleared()
        {
            yield return Load(Level02);
            AccessDoor door = FindNamed("Entrance Door (closes behind)").GetComponent<AccessDoor>();
            Assert.IsTrue(door.State == AccessDoor.DoorState.Closed || door.State == AccessDoor.DoorState.Closing, $"The security door closes behind the walk in. {door.State}");
            Assert.Greater(X, door.transform.position.x + 1f, "The protagonist is through it.");
            Assert.IsTrue(player.IsGrounded && !player.ControlLocked, "Control is back after the walk in.");

            // The hall is one of the big rooms: its camera zone pulls the view well back.
            CameraZone hallView = FindNamed("Room 01b Transportation Hall").GetComponentInChildren<CameraZone>(true);
            Assert.NotNull(hallView, "The hall has its own camera zone.");
            Assert.GreaterOrEqual(hallView.ExtraDistance, 15f, "Entering the hall widens the view.");

            // In the hall (it is switched on once the player is there), a carriage runs on the elevated line behind the glass.
            Teleport(new Vector3(FindNamed("Room 01b Transportation Hall").transform.position.x + 12f, 1f, 0f));
            yield return WaitReal(0.5f);
            Transform line = FindNamed("Transport Line (hall)").transform;
            Transform carriage = line.GetChild(0);
            float carriageX = carriage.position.x;
            yield return WaitReal(1f);
            Assert.Greater(Mathf.Abs(carriage.position.x - carriageX), 1.5f, "The carriage is moving.");
            Assert.Greater(carriage.position.y, 8f, "Up on the elevated line.");

            // The hall's small gap after the barrier: a plain running jump.
            Vector2 gap = GapAfter(65f);
            Assert.That(gap.y - gap.x, Is.InRange(2f, 5f), "A small gap, well inside the jump.");
            bool made = false;
            yield return JumpGap(gap, true, r => made = r);
            Assert.IsTrue(made, $"The gap is cleared. At {player.transform.position}");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Level02_ServicePassage_SlideUnderTheHood_ThenTheGapRightAfterIsJumped()
        {
            yield return Load(Level02);
            Bounds hood = BoundsOf("Slide Hood");
            Vector2 gap = GapAfter(hood.max.x);
            Assert.That(gap.x - hood.max.x, Is.InRange(4f, 8f), "The gap comes right after the hood, with room to land and run.");
            Teleport(new Vector3(hood.min.x - 9f, 1f, 0f));
            yield return WaitReal(0.5f);
            yield return HoldRun();
            yield return WaitRealUntil(() => X >= hood.min.x - 2f, 4f);
            yield return Tap(keyboard.sKey);
            bool slid = false;
            yield return WaitRealUntil(() => { slid |= player.IsSliding; return X > hood.max.x + 0.3f; }, 4f);
            Assert.IsTrue(slid, "The slide starts before the hood.");
            Assert.Greater(X, hood.max.x, $"Under the hood and out the far side. At {player.transform.position}, {Describe()}");
            yield return WaitRealUntil(() => X >= gap.x - 0.3f, 3f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => (player.IsGrounded && X > gap.x + 0.5f) || player.transform.position.y < -1.5f, 3f);
            yield return ReleaseAll();
            Assert.IsTrue(player.IsGrounded && X >= gap.y && player.transform.position.y > -0.5f, $"The gap is cleared. At {player.transform.position}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level02_TransferSpan_ThePlatformCarriesThePlayerAcross_AFallIntoTheShaftRestartsTheSpan()
        {
            yield return Load(Level02);
            MovingPlatform platform = FindNamed("Transfer Platform").GetComponent<MovingPlatform>();
            float west = BoundsOf("West Lip Floor").max.x;
            float east = BoundsOf("East Lip Floor").min.x;
            RoomReset span = ResetOf("Room 03b Transfer Span (assembled)");
            Assert.Greater(east - west, 10f, "The shaft is far too wide to jump: the platform is the way across.");

            // Waiting at the west lip, the platform comes over on its fixed route.
            Teleport(new Vector3(west - 3f, 1f, 0f));
            yield return WaitReal(0.4f);
            yield return WaitRealUntil(() => platform.transform.position.x < west + 2f, 25f);
            Assert.Less(platform.transform.position.x, west + 2f, "The platform arrives at the near lip.");
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X >= platform.transform.position.x - 0.3f, 3f);
            Release(keyboard.dKey);
            yield return WaitRealUntil(() => platform.transform.position.x > east - 2f, 20f);
            Assert.Greater(X, east - 4f, $"It carries the player across. At {player.transform.position}, platform {platform.transform.position}");
            Assert.Greater(player.transform.position.y, -0.5f, "Still on top of it.");
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X > east + 1.5f, 3f);
            Release(keyboard.dKey);
            yield return WaitReal(0.3f);
            Assert.IsTrue(player.IsGrounded && X > east && player.transform.position.y > -0.5f, $"Off onto the far lip. At {player.transform.position}");

            // Dropping into the open shaft (away from the platform) restarts the span from its west lip.
            float open = platform.transform.position.x > (west + east) * 0.5f ? west + 2f : east - 2f;
            Teleport(new Vector3(open, 1f, 0f));
            yield return WaitRealUntil(() => player.transform.position.y < -6f, 3f);
            Assert.Less(player.transform.position.y, -6f, "Nothing stops the fall into the shaft.");
            yield return WaitForTheReturnTo(span, 8f);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level02_CurvedWall_UpWallA_TheWallJumpClearsTheSpikes_WallB_OntoTheLanding_WhereTheGateAheadIsShut()
        {
            yield return Load(Level02);
            float centre = FindNamed("Wall A (first wall)").transform.position.x;
            float under = BoundsOf("Obstruction (on Wall A)").min.y;
            Bounds landing = BoundsOf("Landing Floor");
            TraversalHazard spikes = FindNamed("Wall Run Spikes (on Wall A)").GetComponentInChildren<TraversalHazard>(true);
            Assert.AreSame(ResetOf(Climb), spikes.Room, "The spikes send the player back to the start of the climb.");
            Assert.IsNotNull(FindNamed("Wall B (opposite wall)").GetComponent<CurvedWall>(), "The opposite wall starts from its own curve.");

            // Running out of the tunnel into the curved foot of Wall A becomes the climb.
            Teleport(new Vector3(centre - 10f, 1f, 0f));
            yield return WaitReal(0.5f);
            yield return HoldRun();
            yield return WaitRealUntil(() => player.IsWallRunning, 4f);
            Assert.IsTrue(player.IsWallRunning, $"Running into the curved wall becomes a wall run. At {player.transform.position}");
            yield return WaitRealUntil(() => player.transform.position.y > under - 3.4f || !player.IsWallRunning, 6f);
            Assert.IsTrue(player.IsWallRunning, $"Still climbing below the obstruction. At {player.transform.position}");
            Assert.IsNull(Object.FindAnyObjectByType<TutorialGuide>(), "No wall jump prompt: L01 teaches it.");

            // The obstruction forces the jump across to the opposite wall.
            yield return Tap(keyboard.wKey);
            Assert.IsTrue(player.IsInWallJump, "W wall jumps.");
            yield return WaitRealUntil(() => player.IsWallRunning, 3f);
            yield return null;
            Assert.IsTrue(player.IsWallRunning && X < centre, $"Wall B is caught. At {player.transform.position}");

            // Switching the held direction toward the landing (one key for the other, so the wall is never let go), the run
            // up Wall B goes off its top and onto the landing.
            Release(keyboard.dKey);
            Press(keyboard.aKey);
            yield return null;
            yield return WaitRealUntil(() => !player.IsWallRunning, 6f);
            Assert.Greater(player.transform.position.y, landing.max.y - 2f, $"Wall B is run to its top in one go. At {player.transform.position}");
            yield return WaitRealUntil(() => player.IsGrounded, 4f);
            Assert.IsTrue(player.IsGrounded && player.transform.position.y > landing.max.y - 0.3f && X < centre - 2.5f, $"On the landing at the top of Wall B. At {player.transform.position}, {Describe()}");
            Assert.AreEqual(0, spikes.Hits, "The jump clears the spikes.");
            yield return WaitRealUntil(() => X < landing.min.x + 3.5f, 3f);
            yield return ReleaseAll();
            yield return WaitReal(0.3f);

            // The way on is shut, and the distortion beside the player opens by itself.
            AccessDoor gate = FindNamed(SectionGate).GetComponent<AccessDoor>();
            Assert.AreEqual(AccessDoor.DoorState.Closed, gate.State, "The gate to the next section is shut.");
            yield return WaitRealUntil(() => Inverted().Formed >= 1f, 4f);
            Assert.AreEqual(InvertedSideQuest.Stage.Open, Inverted().CurrentStage, "The distortion opens on the landing.");
            yield return LeapToTheNextSection(centre);
            Assert.Less(X, gate.GetComponent<Renderer>().bounds.min.x, $"The leap does not get past the shut gate. At {player.transform.position}");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Level02_CurvedWall_RunningOnIntoTheSpikes_StartsTheClimbAgain()
        {
            yield return Load(Level02);
            float centre = FindNamed("Wall A (first wall)").transform.position.x;
            GameObject piece = FindNamed("Wall Run Spikes (on Wall A)");
            TraversalHazard spikes = piece.GetComponentInChildren<TraversalHazard>(true);
            Bounds seen = piece.GetComponentInChildren<Renderer>(true).bounds;
            foreach (Renderer part in piece.GetComponentsInChildren<Renderer>(true))
            {
                seen.Encapsulate(part.bounds);
            }

            // What fails the player is a little smaller than what they see, on every side.
            foreach (BoxCollider box in spikes.GetComponents<BoxCollider>())
            {
                Assert.IsTrue(seen.min.x < box.bounds.min.x && seen.min.y < box.bounds.min.y && seen.max.y > box.bounds.max.y, $"The spikes stand out past their hazard. Seen {seen}, hazard {box.bounds}");
            }

            Teleport(new Vector3(centre - 10f, 1f, 0f));
            yield return WaitReal(0.5f);
            yield return HoldRun();
            yield return WaitRealUntil(() => spikes.Hits > 0, 8f);
            float touchedAt = player.transform.position.y;
            yield return ReleaseAll();
            Assert.Greater(spikes.Hits, 0, $"Running on up the wall touches the spikes. At {player.transform.position}");
            Assert.Greater(touchedAt, 9f, "Up on the wall, not at its foot.");
            yield return WaitForTheReturnTo(ResetOf(Climb), 8f, " after the spikes");
        }

        //==================== L02: THE INVERTED SECTION =====================
        private const string Climb = "Room 04 Curved Wall (assembled)";
        private const string SectionGate = "Gate (opens after the inverted section)";

        // The running leap from the landing across the shaft, towards the gate and the next section behind it.
        private IEnumerator LeapToTheNextSection(float centre)
        {
            yield return HoldRun();
            yield return WaitRealUntil(() => X >= centre - 3.3f, 3f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => (player.IsGrounded && X > centre - 2.5f) || player.transform.position.y < 16f, 3f);
            yield return ReleaseAll();
        }

        private IEnumerator EnterTheSection()
        {
            yield return Load(Level02);
            Teleport(new Vector3(292.4f, BoundsOf("Landing Floor").max.y + 1f, 0f));
            SnapCameras();
            yield return WaitRealUntil(() => Inverted().Formed >= 1f, 5f);
            Assert.AreEqual(InvertedSideQuest.Stage.Open, Inverted().CurrentStage, "Standing on the landing opens the distortion.");
            yield return WalkIn(null, true);
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator Level02_InvertedSection_TheSlideTheCarrierAndTheLeap_ThenTheGateOpens_AndTheLeapReachesTheNextSection()
        {
            yield return EnterTheSection();
            InvertedSideQuest quest = Inverted();
            AccessDoor gate = FindNamed(SectionGate).GetComponent<AccessDoor>();
            StandsInverted("On arrival.");
            Assert.AreEqual(0f, InvertedHeight, 0.1f, "On the arrival deck.");
            Assert.AreEqual(239.5f, X, 0.3f, "At the start of the deck.");
            Assert.Greater(player.Facing.x, 0f, "Facing the way the route goes.");
            Assert.AreEqual("CM Inverted Camera", ActiveCamera());
            Assert.IsNull(Object.FindAnyObjectByType<TutorialGuide>(), "No prompts in L02.");
            float began = Time.realtimeSinceStartup;

            // One run: the gap, then the slide under the hood, which is too low to walk under.
            yield return HoldRun();
            yield return WaitRealUntil(() => X >= 246.5f, 4f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => X >= 255.4f, 4f);
            Assert.IsTrue(player.IsGrounded, $"Gap 1 is cleared with room to run on. At {player.transform.position}");
            yield return Tap(keyboard.sKey);
            bool slid = false;
            yield return WaitRealUntil(() => { slid |= player.IsSliding; return X > 261.8f; }, 4f);
            yield return ReleaseAll();
            Assert.IsTrue(slid, "The slide starts before the hood.");
            Assert.Greater(X, 261.5f, $"Under the hood and out the far side. At {player.transform.position}, {Describe()}");
            yield return WaitReal(0.3f);
            StandsInverted("After the slide.");

            // The carrier: the player rides across on its underside.
            MovingPlatform carrier = FindNamed("3 Carrier (rides on its underside)").GetComponent<MovingPlatform>();
            if (X < 266.5f)
            {
                yield return WalkTo(266.5f);
            }

            yield return WaitRealUntil(() => carrier.Progress < 0.02f, 16f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X >= carrier.transform.position.x - 0.3f, 3f);
            yield return ReleaseAll();
            StandsInverted("On the carrier.");
            yield return WaitRealUntil(() => carrier.Progress > 0.98f, 10f);
            Assert.Greater(X, 282f, $"Carried across. At {player.transform.position}, carrier {carrier.transform.position}");
            StandsInverted("Across the span.");
            yield return WalkTo(288f);
            StandsInverted("On the far deck.");
            Assert.AreEqual(2, quest.Checkpoint, "The far deck is the last checkpoint.");

            // The twin of the leap over the shaft, down to where the gate stands open.
            yield return HoldRun();
            yield return WaitRealUntil(() => X >= 298f, 4f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => (X > 304.6f && player.IsGrounded) || InvertedHeight < -8f, 5f);
            yield return ReleaseAll();
            yield return WaitReal(0.35f);
            StandsInverted("Beyond the gate.");
            Assert.AreEqual(-2.5f, InvertedHeight, 0.2f, $"The leap lands beyond the gate. At {player.transform.position}");
            Assert.AreEqual(0, quest.Falls, "Without a fall.");
            Assert.AreEqual(AccessDoor.DoorState.Closed, gate.State, "The real gate waits for the end of the route.");
            Debug.Log($"[Inverted section] The route took {Time.realtimeSinceStartup - began:0.0} s.");

            // The way out leads back to the landing, facing the gate as it opens.
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Passing, 4f);
            yield return ReleaseAll();
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Completed && !player.ControlLocked, 6f);
            Assert.AreEqual(InvertedSideQuest.Stage.Completed, quest.CurrentStage);
            Assert.AreEqual(AccessDoor.DoorState.Opening, gate.State, "The gate is still on its way up when the view opens.");
            OnTheLanding("after the route");
            Assert.Greater(player.Facing.x, 0f, "Facing the gate.");
            Vector3 seen = Camera.main.WorldToViewportPoint(new Vector3(301.04f, 22.5f, 0f));
            Assert.IsTrue(seen.x > 0f && seen.x < 1f && seen.y > 0f && seen.y < 1f, $"The gate is in view. {seen}");
            yield return WaitRealUntil(() => gate.State == AccessDoor.DoorState.Open, 5f);
            Assert.AreEqual(AccessDoor.DoorState.Open, gate.State);

            // The leap the shut gate stopped before now reaches the next section.
            float centre = FindNamed("Wall A (first wall)").transform.position.x;
            Press(keyboard.aKey);
            yield return WaitRealUntil(() => X < 289f, 4f);
            yield return ReleaseAll();
            yield return WaitReal(0.2f);
            Assert.AreEqual(InvertedSideQuest.Stage.Completed, quest.CurrentStage, "The distortion has closed for good.");
            yield return LeapToTheNextSection(centre);
            Assert.IsTrue(player.IsGrounded && X > centre + 3f && Feet.y > 19f, $"The leap lands on the next section. At {player.transform.position}");

            // Starting the climb again does not shut what has been opened.
            ResetOf(Climb).ResetRoom();
            yield return WaitReal(0.5f);
            Assert.AreEqual(AccessDoor.DoorState.Open, gate.State, "The gate stays open.");
        }

        private void OnTheLanding(string when)
        {
            Assert.IsFalse(player.GravityInverted, $"Gravity is back to normal {when}.");
            Assert.IsTrue(player.IsGrounded, $"Standing {when}. At {player.transform.position}");
            Assert.AreEqual(22f, Feet.y, 0.15f, $"On the landing {when}. Feet {Feet}");
            Assert.AreEqual(292.4f, X, 0.3f, $"At the return point {when}.");
            Assert.Greater(Vector3.Dot(player.transform.up, Vector3.up), 0.99f, $"The right way up {when}.");
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), $"The gameplay camera {when}.");
            Assert.IsFalse(FindNamed("Inverted Area (off until entered)").activeSelf, $"The area is off {when}.");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator Level02_InvertedSection_AFallReturnsToTheLastLanding_AndTheResetKeyLeadsBackToTheLanding_WithTheGateStillShut()
        {
            yield return EnterTheSection();
            InvertedSideQuest quest = Inverted();
            MovingPlatform carrier = FindNamed("3 Carrier (rides on its underside)").GetComponent<MovingPlatform>();
            Assert.AreEqual(3, quest.Checkpoints.Count);
            int fall = 0;

            // Where the player stands, which way they walk off (1 right, -1 left), and where they come back to.
            foreach (Vector3 ledge in new[] { new Vector3(245.4f, 1f, 239.5f), new Vector3(252.4f, -1f, 252.6f), new Vector3(267f, 1f, 266.2f), new Vector3(296.6f, 1f, 288.5f) })
            {
                fall++;
                yield return StandInverted(ledge.x, 0f);
                yield return WaitRealUntil(() => carrier.transform.position.x > 277f, 12f);
                Press(ledge.y > 0f ? keyboard.dKey : keyboard.aKey);
                yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 4f);
                yield return ReleaseAll();
                Assert.IsTrue(FacilityUI.Current.IsReturning, $"Walking off at x {ledge.x} is a fall. At {player.transform.position}");
                Assert.Greater(player.transform.position.y, InvertedFloor + 3f, "The fall goes up.");
                yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && !player.ControlLocked, 8f);
                yield return WaitReal(0.4f);
                StandsInverted($"After fall {fall}.");
                Assert.AreEqual(ledge.z, X, 0.3f, $"Fall {fall}: back on the last landing reached.");
                Assert.AreEqual(fall, quest.Falls);
            }

            // The reset key leads back to the landing. The gate stays shut and the way in open, and a new visit starts at the arrival.
            yield return Tap(keyboard.rKey);
            yield return ReleaseAll();
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Open && !player.ControlLocked, 6f);
            yield return WaitReal(0.4f);
            OnTheLanding("after the reset key");
            Assert.AreEqual(AccessDoor.DoorState.Closed, FindNamed(SectionGate).GetComponent<AccessDoor>().State, "Only the end of the route opens the gate.");
            yield return WalkIn(null, true);
            Assert.AreEqual(239.5f, X, 0.3f, "A new visit starts at the arrival.");
            StandsInverted("On the second visit.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level02_FallingInfrastructure_TheLavaPourKeepsAFixedCycle_TheStreamAndThePitSendThePlayerBack_CrossingBetweenPoursIsSafe()
        {
            yield return Load(Level02);
            Assert.AreEqual(0, Object.FindObjectsByType<FallingObstacleSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "The drop chutes are gone.");
            Transform section = FindNamed("Room 05 Falling Infrastructure").transform;
            RoomReset room = ResetOf("Room 05 Falling Infrastructure");
            float floor = section.position.y;
            Bounds pit = BoundsOf("Lava Pit Floor");
            float near = pit.min.x, far = pit.max.x, centre = pit.center.x;
            Assert.That(far - near, Is.InRange(3f, 5f), "An open pit, well inside the jump.");
            System.Func<string, Bounds> inSection = n =>
            {
                foreach (Transform t in section.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == n)
                    {
                        return t.GetComponent<Renderer>().bounds;
                    }
                }

                Assert.Fail($"Room 05 has '{n}'.");
                return default;
            };
            Assert.Less(inSection("Floor 2").max.x, near + 0.01f, "The floor stops at the pit.");
            Assert.Greater(inSection("Floor 2b (after the lava pit)").min.x, far - 0.01f, "And starts again after it.");

            // The pour sits outside the rooms that are switched off, so its cycle never stops.
            Teleport(new Vector3(near - 3.5f, floor + 1f, 0f));
            yield return WaitReal(0.5f);
            GameObject pour = FindNamed("Lava Pour (always on)");
            Assert.IsTrue(pour.activeInHierarchy, "The pour is running.");
            Assert.IsFalse(pour.transform.IsChildOf(section), "The pour stays outside the switched rooms, so the cycle never stops.");
            BoxCollider stream = pour.transform.Find("Stream Hazard").GetComponent<BoxCollider>();
            TraversalHazard streamHazard = stream.GetComponent<TraversalHazard>();
            TraversalHazard pitHazard = FindNamed("Lava Pit Hazard").GetComponent<TraversalHazard>();
            GameObject lamp = pour.transform.Find("Nozzle/Warning Lamp (lit)").gameObject;
            ParticleSystem streamParticles = pour.transform.Find("Stream").GetComponent<ParticleSystem>();
            Assert.AreSame(room, streamHazard.Room, "Touching the stream restarts Room 05.");
            Assert.AreSame(room, pitHazard.Room, "Falling into the lava restarts Room 05.");

            // The cycle: the stream crosses the route one fixed interval after the last time, the warning lamp comes on well
            // before, and the deadly part only while the lava itself is falling through the route.
            var onTimes = new List<float>();
            var lampTimes = new List<float>();
            bool wasOn = stream.enabled, lampWas = lamp.activeSelf, lavaThere = true;
            float until = Time.realtimeSinceStartup + 8.2f;
            while (Time.realtimeSinceStartup < until)
            {
                if (lamp.activeSelf && !lampWas)
                {
                    lampTimes.Add(Time.time);
                }

                if (stream.enabled && !wasOn)
                {
                    onTimes.Add(Time.time);
                }

                if (stream.enabled)
                {
                    var alive = new ParticleSystem.Particle[streamParticles.particleCount];
                    int count = streamParticles.GetParticles(alive);
                    bool inRoute = false;
                    for (int i = 0; i < count; i++)
                    {
                        inRoute |= alive[i].position.y < stream.bounds.max.y && alive[i].position.y > stream.bounds.min.y;
                    }

                    lavaThere &= inRoute;
                }

                wasOn = stream.enabled;
                lampWas = lamp.activeSelf;
                yield return null;
            }

            Assert.GreaterOrEqual(onTimes.Count, 2, "The stream crosses the route on its cycle.");
            Assert.AreEqual(3.5f, onTimes[1] - onTimes[0], 0.06f, "One fixed cycle, nothing random.");
            Assert.IsTrue(lavaThere, "The deadly part is only on while lava is falling through the route.");
            Assert.GreaterOrEqual(lampTimes.Count, 1, "The warning lamp lights each cycle.");
            float lead = Mathf.Repeat(onTimes[0] - lampTimes[0], 3.5f);
            Assert.That(lead, Is.InRange(1.2f, 1.7f), "The lamp warns well before the stream reaches the route.");

            // Jumping into the falling stream sends the player back to the start of the room.
            yield return WaitRealUntil(() => stream.enabled, 4f);
            int streamHits = streamHazard.Hits;
            Teleport(new Vector3(centre, floor + 2.2f, 0f));
            yield return WaitRealUntil(() => streamHazard.Hits > streamHits, 1f);
            Assert.Greater(streamHazard.Hits, streamHits, "The stream fails the player.");
            yield return WaitForTheReturnTo(room, 8f, " after the stream");

            // Missing the jump between pours: the player falls into the lava, and is sent back.
            Teleport(new Vector3(near - 3.5f, floor + 1f, 0f));
            yield return WaitReal(0.3f);
            yield return WaitRealUntil(() => !stream.enabled, 4f);
            yield return WaitRealUntil(() => stream.enabled, 4f);
            yield return WaitRealUntil(() => !stream.enabled, 4f);
            int pitHits = pitHazard.Hits, streamHitsBetween = streamHazard.Hits;
            Teleport(new Vector3(centre, floor + 0.5f, 0f));
            yield return WaitRealUntil(() => pitHazard.Hits > pitHits, 2f);
            Assert.Greater(pitHazard.Hits, pitHits, $"The pit is open: the player falls into the lava. At {player.transform.position}");
            Assert.AreEqual(streamHitsBetween, streamHazard.Hits, "No stream between pours.");
            yield return WaitForTheReturnTo(room, 8f, " after the lava");

            // Crossing between pours, from a standstill just past the slide hood and only walking (no run key), clears it.
            float hoodEnd = inSection("Slide Hood 1").max.x;
            Assert.That(near - hoodEnd, Is.InRange(3.5f, 6f), "Room to stop after the hood and watch the pour.");
            Teleport(new Vector3(hoodEnd + 0.3f, floor + 1f, 0f));
            yield return WaitReal(0.4f);
            yield return WaitRealUntil(() => stream.enabled, 4f);
            yield return WaitRealUntil(() => !stream.enabled, 4f);
            int failsBefore = streamHazard.Hits + pitHazard.Hits;
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X >= near - 0.3f, 3f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => (player.IsGrounded && X > near + 0.5f) || player.transform.position.y < floor - 1.5f, 3f);
            yield return ReleaseAll();
            Assert.AreEqual(failsBefore, streamHazard.Hits + pitHazard.Hits, "Not hit.");
            Assert.IsTrue(player.IsGrounded && X > far && player.transform.position.y > floor - 0.3f, $"Across the lava pit. At {player.transform.position}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level02_ObservationIntake_TheDoorOpensItself_TheProtagonistWalksIn_TheWideShotHolds_ThenTheObservationSection()
        {
            yield return Load(Level02);
            DoorOpensItself opens = FindNamed("Intake Door Opens Itself").GetComponent<DoorOpensItself>();
            ScriptedRun walk = FindNamed("Intake Walk (ending)").GetComponent<ScriptedRun>();
            AccessDoor door = ExitDoorOf(FindNamed("Room 06 Observation Intake").GetComponent<GeneratedRoom>());
            Assert.AreEqual(Level03, walk.NextScene, "The intake leads into the Observation Section.");
            Assert.AreEqual("ACCESSING SECTOR", walk.LoadingMessage);
            float doorX = door.transform.position.x;
            float floor = FindNamed("Room 06 Observation Intake").transform.position.y;
            Teleport(new Vector3(doorX - 22f, floor + 1f, 0f));
            yield return WaitReal(0.5f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The large door is sealed at first.");

            // Walking up the landing, the door opens by itself; a few metres on, the walk in takes over.
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => opens.Opened, 5f);
            Assert.IsTrue(opens.Opened, $"The door opens by itself. At {player.transform.position}");
            yield return WaitRealUntil(() => walk.Started, 5f);
            Release(keyboard.dKey);
            Assert.IsTrue(walk.Started, $"Near the door, the walk in starts. At {player.transform.position}");
            yield return null;
            Assert.IsTrue(player.ControlLocked, "Control is taken.");
            Assert.IsTrue(FacilityUI.Current.IsCutscene, "Letterbox.");
            Assert.IsTrue(IsOpenOrOpening(door), $"The door is open for the walk in. {door.State}");

            // The wide shot holds while the protagonist walks in and is gone; then the loading screen.
            bool wide = false, seen = false;
            yield return WaitRealUntil(() =>
            {
                if (ActiveCamera() == "CM Intake Reveal (still)")
                {
                    wide = true;
                    Vector3 v = Camera.main.WorldToViewportPoint(player.transform.position + Vector3.up);
                    seen |= v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
                }

                return FacilityUI.Current.LoadingVisible;
            }, 20f);
            Assert.IsTrue(wide, "The camera stays back on the wide shot of the intake.");
            Assert.IsTrue(seen, "The protagonist is seen walking in on it.");
            Assert.Greater(X, doorX, "Through the door.");
            Assert.IsTrue(FacilityUI.Current.LoadingVisible, "The loading screen comes up.");
            Assert.AreEqual("ACCESSING SECTOR", FacilityUI.Current.LoadingMessage);
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level03, 15f);
            Assert.AreEqual(Level03, SceneManager.GetActiveScene().name);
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
        public IEnumerator ObservationSection_TheFigureFadesAsThePlayerArrives_AndStaysGone()
        {
            yield return Load(Level03);
            ObservedFigure figure = Object.FindAnyObjectByType<ObservedFigure>(FindObjectsInactive.Include);
            float still = figure.StillSeconds, fade = figure.FadeSeconds;
            Assert.Greater(fade, 1f, "The fade is slow, never one step.");
            TeleportToFeet(new Vector3(figure.transform.position.x - 14f, 0f, 0f));
            yield return WaitReal(1f);
            Assert.AreEqual(1f, figure.Presence, 0.001f, "Before the player arrives the figure is simply there.");
            TeleportToFeet(new Vector3(figure.transform.position.x - 2f, 0f, 0f));
            float arrivedAt = Time.realtimeSinceStartup;
            yield return WaitReal(still * 0.6f);
            Assert.AreEqual(1f, figure.Presence, 0.001f, "At first it just stands there.");
            yield return WaitRealUntil(() => Time.realtimeSinceStartup - arrivedAt > still + fade * 0.5f, 10f);
            Assert.That(figure.Presence, Is.InRange(0.05f, 0.95f), $"After {still:0.0} s it is fading, not gone at once.");

            // Walking on does not stop it: it fades out completely, and stays gone.
            TeleportToFeet(new Vector3(figure.transform.position.x + 12f, 0f, 0f));
            yield return WaitRealUntil(() => figure.Gone, fade + 2f);
            Assert.IsTrue(figure.Gone, "Gone after the slow fade.");
            TeleportToFeet(new Vector3(figure.transform.position.x, 0f, 0f));
            yield return WaitReal(0.5f);
            Assert.IsTrue(figure.Gone, "Coming back shows an empty chamber.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Cutscenes_BringInTheLetterbox_AndTakeItAwayAfter()
        {
            GameProgress.Clear();
            yield return SceneManager.LoadSceneAsync(Level03, LoadSceneMode.Single);
            yield return null;
            Gather();
            WalkIn walk = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            yield return WaitRealUntil(() => walk.Stage == "Walking In", 5f);
            yield return WaitReal(0.6f);
            Assert.IsTrue(FacilityUI.Current.IsCutscene, "The walk in is a cutscene.");
            Assert.Greater(FacilityUI.Current.Letterbox, 0.95f, "The letterbox is in during it.");
            yield return WaitRealUntil(() => walk.Finished, 20f);
            yield return WaitReal(0.7f);
            Assert.IsFalse(FacilityUI.Current.IsCutscene);
            Assert.Less(FacilityUI.Current.Letterbox, 0.01f, "And out again once control is back.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_TheCameraStepsBackNearASecurityCamera_AndAtTheCameraPanel()
        {
            yield return Load(Level03);
            CameraWallRunFraming framing = FindNamed("CM Follow Camera").GetComponent<CameraWallRunFraming>();
            ControlPanel watcher = Panel("Watcher Switch (camera power)");
            SecurityCamera cam = GateCamera();
            TeleportToFeet(new Vector3(cam.transform.position.x + 30f, 3f, 0f));
            yield return WaitReal(1.5f);
            float away = framing.ZoneDistance;
            TeleportToFeet(new Vector3(cam.transform.position.x - 3f, 3f, 0f));
            yield return WaitReal(1.5f);
            Assert.GreaterOrEqual(framing.ZoneDistance, 4f - 0.01f, "Near a security camera the view steps back a little.");
            TeleportToFeet(new Vector3(watcher.transform.position.x - 0.8f, 3f, 0f));
            yield return WaitReal(1.5f);
            Assert.GreaterOrEqual(framing.ZoneDistance, 4f - 0.01f, "At the panel that works the camera too.");
            Assert.Less(away, 4f, $"Away from them the usual framing ({away:0.0}).");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_OnlyTheWritingCanBeObserved_ThePromptAndCamera()
        {
            yield return Load(Level03);
            ObservationPoint[] points = Object.FindObjectsByType<ObservationPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(1, points.Length, "One observation point is left in the section.");
            ObservationPoint point = points[0];
            Assert.AreEqual("Observation Point 3 (Recently Used Rooms)", point.name, "The one that looks at MEMORY and DRONES.");
            Teleport(point.transform.position + new Vector3(0f, 1f, 0f));
            yield return WaitRealUntil(() => point.PromptText.Contains("OBSERVE"), 3f);
            Assert.AreEqual("[E]  OBSERVE", point.PromptText, "The prompt in range.");
            yield return Tap(keyboard.eKey);
            yield return WaitRealUntil(() => point.IsObserving, 2f);
            yield return WaitReal(2.5f);
            Assert.AreEqual("CM Observation Camera", ActiveCamera(), "The view is on the writing.");
            Assert.AreEqual("[E]  RETURN", Object.FindAnyObjectByType<ObservationCameraController>().ExitPromptText, "While observing, the prompt is the way back, with the real key.");
            Assert.AreEqual(string.Empty, point.PromptText, "The observe prompt is gone while observing.");
            yield return Tap(keyboard.eKey);
            yield return WaitRealUntil(() => !point.IsObserving && player.enabled && !player.ControlLocked, 4f);
            yield return WaitRealUntil(() => ActiveCamera() == "CM Follow Camera", 3f);
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), "Back to the gameplay camera.");
            yield return WaitRealUntil(() => point.PromptText.Contains("OBSERVE"), 3f);
            Assert.AreEqual("[E]  OBSERVE", point.PromptText, "The observe prompt is back.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ObservationSection_TheCameraWatchesTheGatePanels_BeingSeenIsABreach_Interception_Contained_Retry()
        {
            yield return Load(Level03);
            ObservationSectionSequence seq = Object.FindAnyObjectByType<ObservationSectionSequence>(FindObjectsInactive.Include);
            AccessDoor gate = FindNamed("Security Gate").GetComponent<AccessDoor>();
            ControlPanel first = Panel("Access Panel 1");
            ControlPanel second = first;
            ControlPanel watcher = Panel("Watcher Switch (camera power)");
            SecurityCamera cam = GateCamera();
            Assert.AreEqual(AccessDoor.DoorState.Closed, gate.State, "The gate is sealed.");
            Assert.IsTrue(cam.IsActive, "The camera over the gate watches from the start.");

            // Walking under the camera while it is on (it watches the way from the switch to the gate since 2 Dec): seen,
            // once the camera has had the player in view long enough.
            TeleportToFeet(new Vector3(cam.transform.position.x, 3f, 0f));
            yield return WaitReal(0.6f);
            Assert.IsFalse(seq.Breached, $"A moment in view is not yet a breach. Detection {cam.Detection:0.00}");
            Assert.Greater(cam.Detection, 0.2f, "But the camera's alarm is building.");
            yield return WaitRealUntil(() => seq.Breached, 4f);
            Assert.IsTrue(seq.Breached, $"The camera sees the player. Stage {seq.Stage}");
            SecurityDrone[] launched = Object.FindObjectsByType<SecurityDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            yield return WaitRealUntil(() => FacilityUI.Current.MessageText != null, 1f);
            Assert.AreEqual("SECURITY BREACH.", FacilityUI.Current.MessageText);

            // Control is taken at once, in letterbox, and the protagonist walks on a few steps before the drones come.
            yield return WaitRealUntil(() => FacilityUI.Current.IsCutscene, 2f);
            Assert.IsTrue(FacilityUI.Current.IsCutscene && !player.enabled, $"The breach takes control. Stage {seq.Stage}");
            yield return WaitRealUntil(() => seq.Stage == "Walking On", 2f);
            Assert.AreEqual("Walking On", seq.Stage, "The protagonist keeps walking.");
            float walkFrom = X;
            foreach (SecurityDrone drone in launched)
            {
                Assert.IsFalse(drone.transform.Find("Drone Hum (slot)").GetComponent<AudioSource>().isPlaying, $"'{drone.name}' has not launched yet.");
            }

            yield return WaitRealUntil(() => seq.Stage == "Interception", 3f);
            Assert.AreEqual("Interception", seq.Stage, "Then the drones launch.");
            Assert.Greater(Mathf.Abs(X - walkFrom), 0.8f, $"A short walk first. From {walkFrom:0.0} to {X:0.0}");
            yield return null;
            foreach (SecurityDrone drone in launched)
            {
                Assert.IsTrue(drone.transform.Find("Drone Hum (slot)").GetComponent<AudioSource>().isPlaying, $"'{drone.name}' hums as it launches.");
            }

            yield return WaitReal(1.5f);
            Assert.AreEqual("CM Interception (wide)", ActiveCamera(), "A wide view shows both sides.");
            yield return WaitRealUntil(() => FacilityUI.Current.MessageText == "CONTAINED", 6f);
            Assert.AreEqual("CONTAINED", FacilityUI.Current.MessageText, "The capture.");
            float behind = float.MaxValue, ahead = float.MaxValue;
            foreach (SecurityDrone drone in Object.FindObjectsByType<SecurityDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                float dx = drone.transform.position.x - X;
                if (dx < 0f) behind = Mathf.Min(behind, -dx); else ahead = Mathf.Min(ahead, dx);
            }

            Assert.Less(behind, 6f, "Drones closed in from behind.");
            Assert.Less(ahead, 6f, "And from ahead: surrounded.");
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
            Assert.Less(X, cam.transform.position.x - 4f, $"Back at the start of the gate room, out of the camera's view, beside the switch. At {X:0.0}, switch at {watcher.transform.position.x:0.0}");
            Assert.Less(Mathf.Abs(X - watcher.transform.position.x), 2f, "The switch is right there.");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_AGlimpseOfTheCameraIsForgiven_OneWholeSecondInViewIsABreach()
        {
            yield return Load(Level03);
            ObservationSectionSequence seq = Object.FindAnyObjectByType<ObservationSectionSequence>(FindObjectsInactive.Include);
            ControlPanel watcher = Panel("Watcher Switch (camera power)");
            SecurityCamera cam = GateCamera();
            Assert.AreEqual(1f, cam.DetectionSeconds, 0.0001f, "One second in view.");

            // Into the camera's view, under it, and out again before the build-up is complete.
            TeleportToFeet(new Vector3(cam.transform.position.x, 3f, 0f));
            yield return WaitRealUntil(() => cam.IsSeeing, 2f);
            Assert.IsTrue(cam.IsSeeing, "In view.");
            yield return WaitReal(0.7f);
            float built = cam.Detection;
            Assert.Greater(built, 0.5f, "The alarm builds up while the player is seen.");
            Assert.Less(built, 1f, "Not yet complete.");
            TeleportToFeet(new Vector3(watcher.transform.position.x - 0.8f, 3f, 0f));
            yield return WaitReal(0.4f);
            Assert.IsFalse(cam.IsSeeing, "Out of view.");
            Assert.AreEqual(0f, cam.Detection, 0.001f, "The look is forgotten at once.");
            Assert.IsFalse(seq.Breached || cam.IsAlarmed || FacilityUI.Current.IsCutscene || FacilityUI.Current.IsReturning, "A glimpse is forgiven: no breach, no drones, control kept.");
            Assert.IsTrue(player.enabled);

            // A second look starts from nothing, and takes one whole second.
            TeleportToFeet(new Vector3(cam.transform.position.x, 3f, 0f));
            yield return WaitRealUntil(() => cam.IsSeeing, 2f);
            float seenAt = Time.time - Time.deltaTime;
            yield return WaitRealUntil(() => cam.IsAlarmed, 3f);
            float took = Time.time - seenAt;
            Debug.Log($"[Measure] L03 gate camera: red after {took:F3} s in view");
            Assert.That(took, Is.InRange(0.98f, 1.08f), $"Red after one second in view: {took:F3} s.");
            yield return WaitRealUntil(() => seq.Breached, 0.3f);
            Assert.IsTrue(seq.Breached, "And that is the breach.");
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
            Assert.AreEqual(1, seq.PanelCount, "One access panel works the gate.");
            float closedY = gate.transform.position.y;
            foreach (ControlPanel panel in new[] { Panel("Access Panel 1") })
            {
                TeleportToFeet(new Vector3(panel.transform.position.x - 0.8f, 3f, 0f));
                yield return WaitReal(0.4f);
                Assert.AreEqual(AccessDoor.DoorState.Closed, gate.State, "Shut until the panel is used.");
                yield return Tap(keyboard.eKey);
                yield return WaitRealUntil(() => panel.IsOn, 0.3f);
                Assert.IsTrue(panel.IsOn, $"'{panel.name}' answers E. {panel.PromptText}");
            }

            Assert.IsFalse(seq.Breached, "With the watcher off nobody sees the player.");
            float usedAt = Time.realtimeSinceStartup;
            yield return WaitRealUntil(() => gate.State != AccessDoor.DoorState.Closed, 2f);
            Debug.Log($"[Measure] L03 gate: answers {Time.realtimeSinceStartup - usedAt:0.00} s after the panel");
            Assert.Less(Time.realtimeSinceStartup - usedAt, 0.5f, "The gate answers promptly.");
            Assert.AreEqual(0, gate.MovementSoundsPlayed, "Silent until it moves.");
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
            float nextRoom = FindNamed("Room 5 First Swap").transform.position.x;
            yield return WalkTo(nextRoom + 2f);
            Assert.GreaterOrEqual(X, nextRoom + 1f, $"Through the gate into the next room. At {player.transform.position}");
            Assert.IsFalse(seq.Breached || FacilityUI.Current.IsReturning, "Unseen, nothing fails.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ObservationSection_TheFirstSwap_ACutsceneThroughTheRealSwap_ThenTheSwapIsTheirs()
        {
            yield return Load(Level03);
            FirstSwapSequence first = Object.FindAnyObjectByType<FirstSwapSequence>(FindObjectsInactive.Include);
            Swappable crate = FindNamed("First Swap Crate").GetComponent<Swappable>();
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            TeleportToFeet(new Vector3(FindNamed("Room 5 First Swap").transform.position.x + 2f, 3f, 0f));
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

        [UnityTest, Timeout(120000)]
        public IEnumerator SectorPursuit_TheDronesNeverStopChasing_AfterARestart_AndUpTheClimb_UntilTheEndpoint()
        {
            GameProgress.Clear();
            yield return Load(Level01);
            yield return WaitForTheGate();
            SecurityDrone[] drones = Drones();
            DroneRoute route = Object.FindAnyObjectByType<DroneRoute>();
            yield return WaitRealUntil(() => System.Array.TrueForAll(drones, d => d.State == SecurityDrone.DroneState.Searching || d.State == SecurityDrone.DroneState.Pursuing), 10f);

            // The protagonist is moved along the drones' route at the run (and climb) speed, as a running player would go.
            player.enabled = false;
            player.GetComponent<CharacterController>().enabled = false;
            float along = route.DistanceOf(player.transform.position + Vector3.up, 0f, 1000f);
            float t = 0f, restartedAt = -1f, pursuingAgainAt = -1f;
            int climbFrames = 0, climbFramesSeen = 0;
            ScriptedRun end = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
            while (!end.Started && t < 60f)
            {
                float dt = Time.deltaTime;
                t += dt;
                bool climbing = Mathf.Abs(route.DirectionAt(along).y) > 0.7f;
                along = Mathf.Min(along + (climbing ? 8f : 7.6f) * dt, route.Length - 1f);
                player.transform.position = route.PointAt(along) - Vector3.up * 1.5f;

                // A restart (CONTAINED or a fall) puts them behind, searching again, while the player runs on.
                if (restartedAt < 0f && t > 5f)
                {
                    restartedAt = t;
                    foreach (SecurityDrone drone in drones)
                    {
                        drone.PlaceBehindPlayer(12f, true);
                    }
                }

                if (restartedAt > 0f && pursuingAgainAt < 0f && System.Array.TrueForAll(drones, d => d.State == SecurityDrone.DroneState.Pursuing))
                {
                    pursuingAgainAt = t;
                }

                if (climbing && player.transform.position.y > 20f)
                {
                    climbFrames++;
                    climbFramesSeen += System.Array.Exists(drones, d => d.IsVisible()) ? 1 : 0;
                }

                foreach (SecurityDrone drone in drones)
                {
                    Assert.AreNotEqual(SecurityDrone.DroneState.Holding, drone.State, $"'{drone.name}' never stops before the endpoint (at {along:F0} along the route).");
                }

                yield return null;
            }

            Assert.Greater(pursuingAgainAt, 0f, "After the restart the drones take up the chase again, though the player ran out of their sight.");
            Assert.Less(pursuingAgainAt - restartedAt, 3.5f, "Within the search moment.");
            Assert.Greater(climbFrames, 30, "The climb was followed.");
            Assert.Greater(climbFramesSeen / (float)climbFrames, 0.5f, $"Up the climb the drones are seen below for most of it ({climbFramesSeen} of {climbFrames} frames).");
            Assert.IsTrue(end.Started, "The endpoint is reached.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator MainMenu_TwoDronesFloatAboutTheHall_Smoothly_Curious_SilentlyAndSearching()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Single);
            yield return WaitReal(0.5f);
            SecurityDrone[] drones = Object.FindObjectsByType<SecurityDrone>(FindObjectsSortMode.InstanceID);
            Assert.AreEqual(2, drones.Length, "Two drones in the menu hall.");
            var from = new Vector3[drones.Length];
            var last = new Vector3[drones.Length];
            for (int i = 0; i < drones.Length; i++)
            {
                from[i] = last[i] = drones[i].transform.position;
            }

            // Watched for a while: they move about, never jitter, and stop now and then to look at something.
            float fastest = 0f;
            var lookedAt = new HashSet<string>();
            float started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 16f)
            {
                yield return null;
                float dt = Time.deltaTime;
                for (int i = 0; i < drones.Length; i++)
                {
                    Vector3 now = drones[i].transform.position;
                    if (dt > 0.008f)
                    {
                        fastest = Mathf.Max(fastest, Vector3.Distance(last[i], now) / dt);
                    }

                    last[i] = now;
                    if (drones[i].CuriousAbout != null)
                    {
                        lookedAt.Add(drones[i].CuriousAbout.name);
                    }
                }
            }

            for (int i = 0; i < drones.Length; i++)
            {
                Assert.Greater(Vector3.Distance(from[i], drones[i].transform.position), 1f, $"'{drones[i].name}' patrols, it does not just hover.");
                Assert.IsTrue(drones[i].GetComponentInChildren<Light>().enabled, "Its search light is on.");
                Assert.IsFalse(drones[i].transform.Find("Drone Hum (slot)").GetComponent<AudioSource>().isPlaying, "No hum in the menu.");
            }

            Assert.Less(fastest, 3f, "They float smoothly, never faster than a gentle flight and never trembling.");
            Assert.Greater(lookedAt.Count, 0, "Now and then a drone stops to look at something.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator FirstLevels_EveryPitBurns_WithFireFittedToIt_AndTheCameraLooksAhead()
        {
            foreach (string level in new[] { Level00, Level01, Level03 })
            {
                yield return SceneManager.LoadSceneAsync(level, LoadSceneMode.Single);
                yield return null;
                foreach (TraversalHazard pit in Object.FindObjectsByType<TraversalHazard>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (pit.name == "Spikes Hazard")
                    {
                        continue; // The spikes on the wall runs: a hazard on a wall, not a pit.
                    }

                    Transform room = pit.transform.parent.parent;
                    string gap = pit.name.Replace(" Pit Hazard", "");
                    Transform found = room.Find("Elements/Pit Fire " + gap);
                    if (found == null)
                    {
                        found = room.Find("Pit Fire " + gap);
                    }

                    Assert.NotNull(found, $"{level}: '{room.name}/{pit.name}' has fire.");
                    Assert.IsNull(room.Find("Pit Spikes (placeholder) " + gap), $"{level}: the spikes are gone.");
                    Assert.IsNull(room.Find("Elements/Pit Spikes (placeholder) " + gap), $"{level}: the spikes are gone.");

                    PitFire fire = found.GetComponent<PitFire>();
                    Assert.NotNull(fire, $"{level}: '{found.name}' is a Pit Fire.");
                    // The pit's room may still be switched off (rooms load near the player), and a switched-off collider has
                    // no bounds, so they are worked out from the box itself.
                    BoxCollider box = pit.GetComponent<BoxCollider>();
                    Vector3 boxSize = Vector3.Scale(box.size, box.transform.lossyScale);
                    Bounds hazard = new Bounds(box.transform.TransformPoint(box.center), new Vector3(Mathf.Abs(boxSize.x), Mathf.Abs(boxSize.y), Mathf.Abs(boxSize.z)));
                    Assert.AreEqual(hazard.center.x, fire.transform.position.x, 0.2f, $"{level}: under the pit.");
                    Assert.Less(fire.transform.position.y, hazard.min.y, $"{level}: on the floor of the pit.");
                    Assert.AreEqual(hazard.size.x, fire.Width, 0.05f, $"{level}: as wide as the pit.");
                    Assert.AreEqual(hazard.size.z, fire.Depth, 0.05f, $"{level}: as deep as the pit.");
                    Assert.Less(fire.transform.position.y + fire.FlameHeight, hazard.max.y + 2.5f, $"{level}: the flames stay in the pit.");
                    Assert.AreEqual(0, found.GetComponentsInChildren<Collider>(true).Length, $"{level}: the fire only shows the danger; the pit itself fails the player.");
                    Assert.AreEqual(0, found.GetComponentsInChildren<AudioSource>(true).Length, $"{level}: no sound was added.");
                }

                Unity.Cinemachine.CinemachinePositionComposer follow = FindNamed("CM Follow Camera").GetComponent<Unity.Cinemachine.CinemachinePositionComposer>();
                Assert.IsTrue(follow.Lookahead.Enabled && follow.Lookahead.IgnoreY, $"{level}: the camera leads sideways only.");
                Assert.AreEqual(0.35f, follow.Lookahead.Time, 0.001f, $"{level}: by a third of a second of movement.");
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level03_ThePitFire_Burns_Flickers_AndThrowsEmbers_InGameTime()
        {
            yield return Load(Level03);
            PitFire fire = Object.FindAnyObjectByType<PitFire>(FindObjectsInactive.Include);
            Assert.NotNull(fire, "Level 3 has a pit fire.");
            TeleportToFeet(new Vector3(fire.transform.position.x - fire.Width * 0.5f - 3f, fire.transform.position.y + 4.2f, 0f));
            yield return WaitRealUntil(() => fire.isActiveAndEnabled, 3f);
            Assert.IsTrue(fire.isActiveAndEnabled, "Its room is loaded next to the player, and the fire with it.");

            float lowest = float.MaxValue;
            float highest = float.MinValue;
            for (int i = 0; i < 40; i++)
            {
                yield return null;
                lowest = Mathf.Min(lowest, fire.LightNow);
                highest = Mathf.Max(highest, fire.LightNow);
            }

            Assert.IsTrue(fire.FireLight.enabled && fire.FireLight.type == LightType.Point, "A warm light burns in the pit.");
            Assert.Greater(fire.FireLight.color.r, fire.FireLight.color.b * 2f, "It is warm, never cyan.");
            Assert.Greater(highest - lowest, 0.1f, "It flickers.");
            Assert.Greater(lowest, 0f, "It never goes out.");

            foreach (ParticleSystem part in fire.GetComponentsInChildren<ParticleSystem>())
            {
                Assert.IsTrue(part.isPlaying, $"'{part.name}' is burning.");
                Assert.Greater(part.particleCount, 0, $"'{part.name}' has particles up.");
            }

            // The follow camera is still on its way from the level's start, 238 m back: nothing is drawn before it arrives.
            MeshRenderer[] sheets = fire.GetComponentsInChildren<MeshRenderer>();
            yield return WaitRealUntil(() => System.Array.TrueForAll(sheets, sheet => sheet.isVisible), 4f);

            foreach (MeshRenderer sheet in sheets)
            {
                Assert.IsTrue(sheet.enabled && sheet.isVisible || sheet.name == "Heat Haze", $"'{sheet.name}' is drawn.");
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, sheet.shadowCastingMode, $"'{sheet.name}' casts no shadow.");
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Protagonist_AShortDrop_LandsAtOnce_NotHeldInTheFallPose()
        {
            yield return Load(Level03);
            Animator body = player.GetComponentInChildren<Animator>();
            TeleportToFeet(new Vector3(6f, 1.2f, 0f));
            yield return WaitRealUntil(() => !player.IsGrounded, 1f);
            yield return WaitRealUntil(() => player.IsGrounded, 2f);
            Assert.IsTrue(player.IsGrounded);
            yield return WaitReal(0.12f);
            bool falling = body.GetCurrentAnimatorStateInfo(0).IsName("Fall") && !body.IsInTransition(0)
                           || body.IsInTransition(0) && body.GetNextAnimatorStateInfo(0).IsName("Fall");
            Assert.IsFalse(falling, "On the ground the fall pose gives way at once.");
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

            TeleportToFeet(new Vector3(FindNamed("Room 4 Security Gate").transform.position.x + 13f, 3f, 0f));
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
        public IEnumerator ObservationSection_TheHoleAtTheEnd_ACutsceneJumpIn_ThenTheDisplacementGalleryOpensOnTheLanding_Unhurt()
        {
            yield return Load(Level03);
            AllowSwap();
            HoleJump hole = Object.FindAnyObjectByType<HoleJump>(FindObjectsInactive.Include);
            Assert.NotNull(hole, "The section ends at a hole.");
            Assert.AreEqual(LevelGallery, hole.NextScene);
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
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == LevelGallery, 20f);
            Assert.AreEqual(LevelGallery, SceneManager.GetActiveScene().name, "The hole leads to the Displacement Gallery.");
            yield return null;
            Gather();
            HoleLanding landing = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include);
            Assert.NotNull(landing, "The Displacement Gallery opens with the landing.");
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

        //==================== LEVEL 4: DISPLACEMENT GALLERY =====================
        // A crate by name inside one room or section (each room names its crates 1, 2, 3).
        private static Swappable GalleryCrate(string part, string crate)
        {
            GameObject root = FindNamed(part);
            Assert.NotNull(root, $"The level has '{part}'.");
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == crate)
                {
                    return t.GetComponent<Swappable>();
                }
            }

            // Swapping the boxes to the Swap Housing prefab (21 Dec 2026) gave them that prefab's name, so a box that no
            // longer carries its own name is found by its place in the room.
            if (BoxPlaces.TryGetValue(crate, out Vector3[] places))
            {
                foreach (Swappable box in root.GetComponentsInChildren<Swappable>(true))
                {
                    // Where it rested when the level loaded: a swap may have moved it since.
                    Vector3 rested = restPlaces.TryGetValue(box, out Vector3 noted) ? noted : box.transform.localPosition;
                    foreach (Vector3 place in places)
                    {
                        if (Vector3.Distance(rested, place) < 0.05f)
                        {
                            return box;
                        }
                    }
                }
            }

            Assert.Fail($"'{part}' has no '{crate}'.");
            return null;
        }

        private static readonly Dictionary<Swappable, Vector3> restPlaces = new Dictionary<Swappable, Vector3>();

        // Where each box rests in its room. The same number is used in several rooms, each with its own place.
        private static readonly Dictionary<string, Vector3[]> BoxPlaces = new Dictionary<string, Vector3[]>
        {
            { "Swap Crate 1", new[] { new Vector3(12.55f, 2.5f, 0f), new Vector3(13.55f, 3f, 0f), new Vector3(13.55f, 3.5f, 0f) } },
            { "Swap Crate 2", new[] { new Vector3(19.55f, 2.5f, 0f), new Vector3(19.55f, 5.5f, 0f), new Vector3(24.55f, 6.5f, 0f) } },
            { "Swap Crate 3", new[] { new Vector3(26.55f, 2.5f, 0f), new Vector3(25.55f, 8f, 0f) } },
            { "Swap Crate A", new[] { new Vector3(10.61f, 3f, 0f) } },
            { "Swap Crate B", new[] { new Vector3(16.05f, 6f, 0f) } },
            { "Swap Crate C", new[] { new Vector3(10.45f, 8.5f, 0f) } },
            { "Swap Crate D", new[] { new Vector3(16.05f, 11f, 0f) } },
            { "Swap Crate E (decoy)", new[] { new Vector3(18.55f, 2f, 0f) } },
            { "Swap Crate (behind the column)", new[] { new Vector3(22.55f, 4f, 0f) } },
            { "Swap Crate (beyond the glass)", new[] { new Vector3(19.7f, 1f, 0f), new Vector3(16.5f, 1f, 0f) } },
            { "Swap Crate (on the alcove)", new[] { new Vector3(9.54f, 2.8f, 0f) } },
            { "Swap Crate 1 (first landing)", new[] { new Vector3(12.55f, 6f, 0f) } },
            { "Swap Crate 2 (run up deck)", new[] { new Vector3(19.55f, 8.5f, 0f) } },
            { "Swap Crate 1 (beyond the shutter)", new[] { new Vector3(21.6f, 0.5f, 0f) } },
            { "Swap Crate 2 (control platform)", new[] { new Vector3(26.55f, 3.5f, 0f) } },
        };

        // The inverted world's three boxes, in route order: the first is nearest the way in, the last furthest left.
        private static Swappable InvertedCrate(int number)
        {
            var inverted = new List<Swappable>();
            foreach (Swappable box in Object.FindObjectsByType<Swappable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (box.GravityInverted && box.GetComponent<CharacterController>() == null)
                {
                    inverted.Add(box);
                }
            }

            inverted.Sort((a, b) => b.transform.position.x.CompareTo(a.transform.position.x));
            Assert.AreEqual(3, inverted.Count, "The inverted world has three boxes.");
            return inverted[number - 1];
        }

        private IEnumerator StandAt(float x, float floorY)
        {
            ShowAllRooms();
            TeleportToFeet(new Vector3(x, floorY + 0.05f, 0f));
            SnapCameras();
            yield return WaitReal(0.8f);
            Assert.IsTrue(player.IsGrounded, $"Standing at {x}. Feet {Feet}");
        }

        // A swap that must not happen: the player and the crate stay where they are, for the given reason.
        private IEnumerator SwapRefused(Swappable crate, SwapRejection reason, string why)
        {
            Vector3 was = player.transform.position, crateWas = crate.transform.position;
            yield return SwapAimedAt(crate);
            Assert.AreEqual(reason, ability.LastResult, why);
            if (reason == SwapRejection.LineOfSightBlocked)
            {
                SwapFeedback feedback = Object.FindAnyObjectByType<SwapFeedback>();
                Assert.IsTrue(string.IsNullOrEmpty(feedback.LastMessage) && !feedback.IsShowingReason, $"A blocked view is not explained on screen: '{feedback.LastMessage}'.");
            }

            Assert.Less(Vector3.Distance(was, player.transform.position), 0.3f, $"{why} The player stays. At {player.transform.position}");
            Assert.Less(Vector3.Distance(crateWas, crate.transform.position), 0.3f, $"{why} The crate stays.");
        }

        // A crate the player cannot reach from where they stand (aiming at it picks up any nearer crate on the same line).
        private void OutOfReach(Swappable crate, string why)
        {
            Assert.Greater(Vector3.Distance(ability.Origin, crate.Center), ability.Range, why);
        }

        // A swap that must happen: the player ends up standing where the crate stood, on its platform.
        private IEnumerator SwapTaken(Swappable crate, string why)
        {
            Vector3 crateFeet = crate.Anchor;
            yield return SwapAimedAt(crate);
            Assert.AreEqual(SwapRejection.None, ability.LastResult, why);
            yield return WaitRealUntil(() => player.IsGrounded, 2f);
            Assert.AreEqual(crateFeet.x, X, 0.3f, $"{why} Where the crate stood. At {player.transform.position}");
            Assert.AreEqual(crateFeet.y, Feet.y, 0.25f, $"{why} On its platform. Feet {Feet}");
            Assert.IsTrue(player.IsGrounded, $"{why} Standing.");
        }

        // Runs right and jumps once past the given x; true once standing at or above the given height beyond landX.
        private IEnumerator RunAndJump(float jumpAtX, float landX, float landY)
        {
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X >= jumpAtX, 4f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => X > landX + 0.5f && player.IsGrounded, 3f);
            yield return ReleaseAll();
            yield return WaitReal(0.3f);
            Assert.Greater(X, landX, $"Across. At {player.transform.position}");
            Assert.AreEqual(landY, Feet.y, 0.3f, $"On the far side, at its height. Feet {Feet}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04Gallery_OpensOnTheLanding_TheDoorClosesBehind_SwapsOnly_GreyCrates_NoAmbience()
        {
            yield return Load(LevelGallery);
            HoleLanding landing = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include);
            Assert.NotNull(landing, "The level opens on the landing from the Observation Section's hole.");
            yield return WaitForTheLanding();
            Assert.IsTrue(landing.Played, "The landing plays at the start.");
            Assert.IsTrue(player.IsGrounded && !player.ControlLocked, "Standing, with control.");
            Assert.IsTrue(ability.SwapAction.enabled, "The swap is there from the start.");

            // Only the swap: no pads or panels (both are Control Panels), no cameras, no prompts.
            Assert.AreEqual(0, Object.FindObjectsByType<ControlPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "No pressure pads or control panels.");
            Assert.AreEqual(0, Object.FindObjectsByType<SecurityCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "No security cameras.");
            TutorialGuide[] prompts = Object.FindObjectsByType<TutorialGuide>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(1, prompts.Length, "No tutorial, only the way back out of the inverted world.");
            Assert.IsFalse(prompts[0].isActiveAndEnabled, "And that one is off until the player is in there.");

            // Every crate is the pale grey housing crate; every glass wall is the architectural glass (cyan is the swap's).
            int crates = 0, inverted = 0;
            foreach (Swappable s in Object.FindObjectsByType<Swappable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (s.GetComponent<PlaceholderPlayerController>() != null)
                {
                    continue;
                }

                if (s.GetComponentInParent<InvertedSideQuest>(true) != null)
                {
                    inverted++;
                }
                else
                {
                    crates++;
                }

                Assert.AreEqual("ARC_SwapHousing", s.GetComponent<Renderer>().sharedMaterial.name, $"'{s.name}' is the grey crate.");
                Assert.NotNull(s.transform.Find("Frame Top"), $"'{s.name}' is a Swap Housing, with its frame.");
                Assert.AreEqual(1, s.GetComponentsInChildren<Collider>(true).Length, $"'{s.name}': only the box itself is solid, never its frame.");
                Assert.NotNull(s.GetComponent<Rigidbody>(), $"'{s.name}' rests on its platform under gravity.");
            }

            Assert.AreEqual(13, crates, "Thirteen crates over the five test rooms.");
            Assert.AreEqual(3, inverted, "And three in the optional inverted world.");
            foreach (Partition p in Object.FindObjectsByType<Partition>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.AreEqual("ARC_Glass", p.GetComponent<Renderer>().sharedMaterial.name, $"'{p.name}' is clear glass.");
            }

            // No ambience: nothing loops from the start.
            foreach (AudioSource a in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.IsFalse(a.loop && a.playOnAwake && a.clip != null, $"'{a.name}' would be ambience.");
            }

            // The door at the way in closes behind the protagonist.
            AccessDoor door = FindNamed("Entrance Door (closes behind)").GetComponent<AccessDoor>();
            Assert.AreEqual(AccessDoor.DoorState.Open, door.State, "Open as they come out of the landing.");
            yield return WalkTo(6f);
            yield return WaitReal(1.5f);
            Assert.IsTrue(door.State == AccessDoor.DoorState.Closed || door.State == AccessDoor.DoorState.Closing, $"It closes behind them. {door.State}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04Gallery_GlassTransfer_TheGlassStopsTheWalk_OneSwapThroughIt()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            Swappable crate = GalleryCrate("Room 02 Glass Transfer", "Swap Crate (beyond the glass)");
            float glassX = FindNamed("Room 02 Glass Transfer").GetComponentInChildren<Partition>(true).transform.position.x;
            yield return StandAt(glassX - 5f, 0f);
            Press(keyboard.dKey);
            yield return WaitReal(1.5f);
            yield return ReleaseAll();
            Assert.Less(X, glassX, $"The glass stops the walk. At {X}");
            yield return SwapTaken(crate, "One swap through the glass.");
            Assert.Greater(X, glassX, "Beyond the glass.");
            Assert.Less(crate.transform.position.x, glassX, "The crate is on the near side.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_ElevatedExchange_EachCrateOnlyFromTheLandingBefore_ThenTheFarLedge_AFallRestartsWithTheCrates()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            const string room = "Room 03 Elevated Exchange";
            Swappable c1 = GalleryCrate(room, "Swap Crate 1"), c2 = GalleryCrate(room, "Swap Crate 2"), c3 = GalleryCrate(room, "Swap Crate 3");
            Vector3 c1Home = c1.transform.position, c3Home = c3.transform.position;
            float roomX = FindNamed(room).transform.position.x;
            yield return StandAt(roomX + 8.3f, 0f);
            OutOfReach(c2, "Crate 2 is out of reach from the lip.");
            yield return SwapTaken(c1, "Crate 1 from the lip.");
            OutOfReach(c3, "Crate 3 is out of reach from Platform 1.");
            yield return SwapTaken(c2, "Crate 2 from Platform 1.");
            yield return SwapTaken(c3, "Crate 3 from Platform 2.");
            Assert.AreEqual(7.5f, Feet.y, 0.3f, "On the top platform.");
            yield return RunAndJump(roomX + 27.3f, roomX + 31f, 7.5f);

            // Stepping back off the far ledge into the gap restarts the room, with every crate back on its platform.
            Assert.Greater(Vector3.Distance(c1Home, c1.transform.position), 2f, "Crate 1 was moved by the swaps.");
            Press(keyboard.aKey);
            yield return WaitRealUntil(() => X < roomX + 30.5f, 3f);
            yield return ReleaseAll();

            // After a fall this deep the controller carries the fall into the return and slides the player about 2.6 m
            // back from the entry while the screen is dark (14 Dec); they still land on the near lip, inside the room.
            yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 4f);
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && player.IsGrounded && !player.ControlLocked, 8f);
            yield return WaitReal(0.6f);
            Assert.That(X, Is.InRange(roomX + 0.6f, roomX + 8.5f), $"Back on the near lip, inside the room. At {player.transform.position}");
            Assert.AreEqual(0f, Feet.y, 0.3f, $"Standing on the lip. Feet {Feet}");
            Assert.Less(Vector3.Distance(c1Home, c1.transform.position), 0.3f, $"Crate 1 is back on Platform 1. At {c1.transform.position}");
            Assert.Less(Vector3.Distance(c3Home, c3.transform.position), 0.3f, $"Crate 3 is back on Platform 3. At {c3.transform.position}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04Gallery_BlindSpot_AsTheColumnHangsNow_TheCrateIsTakenFromTheGlass_OntoTheShelf()
        {
            // Wherever the column hangs, the room must stay solvable. The log says from where the crate can be taken.
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            const string room = "Room 04 Blind Spot";
            Swappable crate = GalleryCrate(room, "Swap Crate (behind the column)");
            float glassX = FindNamed(room).GetComponentInChildren<Partition>(true).transform.position.x;
            var log = new System.Text.StringBuilder();
            for (float back = 5f; back > 0.8f; back -= 0.3f)
            {
                yield return StandAt(glassX - back, 0f);
                ability.HoldAim(crate.Center - ability.Origin);
                yield return WaitReal(0.15f);
                log.Append($" {back:0.0} m: {(ability.Target == crate ? ability.TargetStatus.ToString() : "not aimed at")} ({Vector3.Distance(player.GetComponent<Swappable>().Center, crate.Center):0.0});");
                ability.ReleaseAim();
            }

            Debug.Log($"[Measure] L04 blind spot, before the glass:{log}");
            Press(keyboard.dKey);
            yield return WaitReal(1.2f);
            yield return ReleaseAll();
            Assert.Greater(X, glassX - 0.8f, $"Up against the glass. At {X}");
            yield return SwapTaken(crate, "At the glass the crate can be taken.");
            Assert.AreEqual(3.5f, Feet.y, 0.3f, "On the high shelf.");
            float from = X;
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X > from + 4f, 4f);
            yield return ReleaseAll();
            Assert.Greater(X, from + 4f, $"And the way on is open from there. At {player.transform.position}");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_BlindSpot_TheColumnBlocksTheLineFromTheApproach_AtTheGlassItIsClear()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            const string room = "Room 04 Blind Spot";
            Swappable crate = GalleryCrate(room, "Swap Crate (behind the column)");
            float glassX = FindNamed(room).GetComponentInChildren<Partition>(true).transform.position.x;
            yield return StandAt(glassX - 2.4f, 0f);
            Assert.LessOrEqual(Vector3.Distance(player.GetComponent<Swappable>().Center, crate.Center), ability.Range, "In reach, so only the column is in the way.");
            yield return SwapRefused(crate, SwapRejection.LineOfSightBlocked, "From the approach the column hides the crate.");
            Press(keyboard.dKey);
            yield return WaitReal(1.2f);
            yield return ReleaseAll();
            Assert.Greater(X, glassX - 0.8f, $"Up against the glass. At {X}");
            yield return SwapTaken(crate, "At the glass the line runs under the column.");
            Assert.AreEqual(3.5f, Feet.y, 0.3f, "On the high shelf.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_VerticalShaft_ZigzagUpToTheExitLedge()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            const string shaft = "Room 05 Vertical Displacement Shaft (assembled)";
            float s0 = FindNamed(shaft).transform.position.x;
            Swappable a = GalleryCrate(shaft, "Swap Crate A"), b = GalleryCrate(shaft, "Swap Crate B"), c = GalleryCrate(shaft, "Swap Crate C"), d = GalleryCrate(shaft, "Swap Crate D");
            yield return StandAt(s0 + 5.4f, 0f);
            OutOfReach(c, "Platform C is out of reach from the lip.");

            // Right at the lip the edge of A's own platform is in the way; a step back clears it.
            yield return StandAt(s0 + 3.6f, 0f);
            yield return SwapTaken(a, "A, from a step back.");
            yield return SwapRefused(c, SwapRejection.LineOfSightBlocked, "C is right above A: its own slab hides it.");
            yield return SwapTaken(b, "B from A.");
            yield return SwapRefused(d, SwapRejection.LineOfSightBlocked, "D is right above B: its own slab hides it.");
            yield return SwapTaken(c, "C from B.");
            yield return SwapTaken(d, "D from C.");
            Assert.AreEqual(10.5f, Feet.y, 0.3f, "Level with the exit ledge.");
            yield return RunAndJump(s0 + 17.9f, s0 + 21f, 10.5f);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_VerticalShaft_TheDecoyLeadsOnlyBackToA_AndTheFallRestarts()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            const string shaft = "Room 05 Vertical Displacement Shaft (assembled)";
            float s0 = FindNamed(shaft).transform.position.x;
            Swappable a = GalleryCrate(shaft, "Swap Crate A"), b = GalleryCrate(shaft, "Swap Crate B"), c = GalleryCrate(shaft, "Swap Crate C"), d = GalleryCrate(shaft, "Swap Crate D"), e = GalleryCrate(shaft, "Swap Crate E (decoy)");
            Vector3 eHome = e.transform.position;
            yield return StandAt(s0 + 3.6f, 0f);
            yield return SwapTaken(a, "A, from a step back.");
            yield return StandAt(s0 + 11.4f, 2.5f);
            yield return SwapTaken(e, "The decoy, taken from the edge of A.");
            Assert.AreEqual(1.5f, Feet.y, 0.3f, "On the decoy's platform.");

            // Nothing leads on from here: every other crate is out of reach or out of sight.
            foreach (Swappable crate in new[] { a, b, c, d })
            {
                yield return SwapAimedAt(crate);
                Assert.AreNotEqual(SwapRejection.None, ability.LastResult, $"'{crate.name}' cannot be taken from the decoy's platform.");
                Assert.AreEqual(1.5f, Feet.y, 0.3f, $"Still there after trying '{crate.name}'.");
            }

            // The decoy itself stands on A now, so the same swap leads back.
            yield return SwapTaken(e, "Back to A with the same crate.");
            Assert.AreEqual(2.5f, Feet.y, 0.3f, "On A.");
            yield return SwapTaken(e, "And over again.");

            // Too wide to jump back: walking off is a fall, and the fall restarts the shaft with the crates in place.
            Press(keyboard.aKey);
            yield return WaitReal(1.5f);
            yield return ReleaseAll();
            yield return WaitForTheReturnTo(ResetOf(shaft), 8f, " after the fall");
            yield return WaitReal(0.6f);
            Assert.Less(Vector3.Distance(eHome, e.transform.position), 0.3f, $"The decoy is back on its platform. At {e.transform.position}");
        }

        //==================== L04: THE INVERTED WORLD =====================
        private const string Shaft = "Room 05 Vertical Displacement Shaft (assembled)";
        private const float InvertedFloor = 150f;

        private InvertedSideQuest Inverted() => Object.FindAnyObjectByType<InvertedSideQuest>(FindObjectsInactive.Include);

        // How far the feet stand from the arrival's surface, measured the player's own way up.
        private float InvertedHeight => InvertedFloor - Feet.y;

        // Platform A, then the decoy: the way a player opens the distortion.
        private IEnumerator OpenTheDistortion()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            yield return StandAt(149.4f, 2.5f);
            yield return SwapTaken(GalleryCrate(Shaft, "Swap Crate E (decoy)"), "The decoy, from the edge of A.");
            InvertedSideQuest quest = Inverted();
            yield return WaitRealUntil(() => quest.Formed >= 1f, 4f);
            Assert.AreEqual(InvertedSideQuest.Stage.Open, quest.CurrentStage, "The swap opens the distortion.");
            Assert.AreEqual(1f, quest.Formed, 0.001f, "Fully formed.");
        }

        // Walks into the distortion and waits until control is back on the other side. The result is how long control was away.
        private IEnumerator WalkIn(System.Action<float> result = null, bool left = false)
        {
            InvertedSideQuest quest = Inverted();
            Press(left ? keyboard.aKey : keyboard.dKey);
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Passing, 3f);
            float started = Time.realtimeSinceStartup;
            yield return ReleaseAll();
            Assert.AreEqual(InvertedSideQuest.Stage.Passing, quest.CurrentStage, $"Walking into it starts the passage. At {player.transform.position}");
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Inside && !player.ControlLocked, 6f);
            float took = Time.realtimeSinceStartup - started;
            result?.Invoke(took);
            Assert.AreEqual(InvertedSideQuest.Stage.Inside, quest.CurrentStage, "In the inverted area.");
            yield return WaitReal(0.3f);
        }

        private void StandsInverted(string where)
        {
            Assert.IsTrue(player.GravityInverted, $"Gravity is turned over. {where}");
            Assert.IsTrue(player.IsGrounded, $"Standing on an overhead surface. {where} At {player.transform.position}");
            Assert.Less(player.transform.position.y, Feet.y, $"The body hangs below the surface the feet are on. {where}");
            Assert.Less(Vector3.Dot(player.transform.up, Vector3.up), -0.99f, $"The body is upside down. {where}");
        }

        private void IsBackInTheShaft(string after)
        {
            Assert.IsFalse(player.GravityInverted, $"Gravity is back to normal {after}.");
            Assert.IsTrue(player.IsGrounded, $"Standing {after}. At {player.transform.position}");
            Assert.AreEqual(1.5f, Feet.y, 0.15f, $"On Platform E {after}. Feet {Feet}");
            Assert.AreEqual(156.7f, X, 0.3f, $"Beside the distortion {after}.");
            Assert.Greater(Vector3.Dot(player.transform.up, Vector3.up), 0.99f, $"The right way up {after}.");
            Assert.IsFalse(player.ControlLocked, $"Control is back {after}.");
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, Camera.main.transform.eulerAngles.z), 0.5f, $"The view is level {after}.");
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), $"The gameplay camera {after}.");
            Assert.IsFalse(FindNamed("Inverted Area (off until entered)").activeSelf, $"The area is off {after}.");
            Assert.AreEqual(new Vector3(0f, -9.81f, 0f), Physics.gravity, "The project's gravity was never touched.");
        }

        // Runs left and jumps as the player's middle passes a point, then waits for the landing on the far side.
        private IEnumerator JumpLeft(bool run, float jumpAtX, float pastX, float height, string what)
        {
            Press(keyboard.aKey);
            yield return null;
            if (run)
            {
                Press(keyboard.leftShiftKey);
            }

            yield return WaitRealUntil(() => X <= jumpAtX, 6f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => (X < pastX && player.IsGrounded) || InvertedHeight < -8f, 8f);
            yield return ReleaseAll();
            yield return WaitReal(0.35f);
            Assert.AreEqual(height, InvertedHeight, 0.25f, $"{what}. At {player.transform.position}");
            StandsInverted(what);
        }

        // A running leap at the curved wall with the run key held, all the way up and onto the landing above it.
        private IEnumerator WallRunLeft(float jumpAtX, float pastX, float height, string what)
        {
            Press(keyboard.aKey);
            yield return null;
            Press(keyboard.leftShiftKey);
            yield return WaitRealUntil(() => X <= jumpAtX, 6f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => player.IsWallRunning || InvertedHeight < -8f, 3f);
            Assert.IsTrue(player.IsWallRunning, $"{what}: the leap catches the wall. At {player.transform.position}");
            yield return WaitRealUntil(() => X < pastX && player.IsGrounded && !player.IsWallRunning, 6f);
            yield return ReleaseAll();
            yield return WaitReal(0.35f);
            Assert.AreEqual(height, InvertedHeight, 0.25f, $"{what}: on the landing above. At {player.transform.position}");
            StandsInverted(what);
        }

        private IEnumerator WalkLeftTo(float x)
        {
            Press(keyboard.aKey);
            yield return WaitRealUntil(() => X <= x, 8f);
            yield return ReleaseAll();
            yield return WaitReal(0.3f);
        }

        private IEnumerator StandInverted(float x, float height)
        {
            Teleport(new Vector3(x, InvertedFloor - height - 1.02f, 0f));
            SnapCameras();
            yield return WaitReal(0.7f);
            StandsInverted($"Placed at x {x}.");
        }

        private IEnumerator PressReset(string from)
        {
            InvertedSideQuest quest = Inverted();
            yield return Tap(keyboard.rKey);
            yield return ReleaseAll();
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Open && !player.ControlLocked, 6f);
            Assert.AreEqual(InvertedSideQuest.Stage.Open, quest.CurrentStage, $"The reset key leads back {from}.");
            yield return WaitReal(0.4f);
            IsBackInTheShaft(from);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_InvertedWorld_TheDecoySwapOpensIt_NothingForcesThePlayerIn_ThePassageTakesTwoToThreeSeconds()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            InvertedSideQuest quest = Inverted();
            GameObject distortion = FindNamed("Distortion (in the shaft, on Platform E)");
            yield return StandAt(149.4f, 2.5f);
            Assert.AreEqual(InvertedSideQuest.Stage.Closed, quest.CurrentStage, "Closed before the swap.");
            Assert.IsFalse(distortion.activeSelf, "Nothing to see before the swap.");
            Assert.IsFalse(FindNamed("Inverted Area (off until entered)").activeSelf, "The area is off.");

            yield return SwapTaken(GalleryCrate(Shaft, "Swap Crate E (decoy)"), "The decoy, from the edge of A.");
            yield return WaitRealUntil(() => quest.Formed >= 1f, 4f);
            Assert.IsTrue(distortion.activeSelf && quest.Formed >= 1f, "It forms after the swap.");
            Vector3 seen = Camera.main.WorldToViewportPoint(distortion.transform.position);
            Assert.IsTrue(seen.x > 0.08f && seen.x < 0.92f && seen.y > 0.08f && seen.y < 0.92f && seen.z > 0f, $"In the gameplay camera's view. {seen}");

            // Standing beside it changes nothing but the sound.
            float x = X;
            yield return WaitReal(3f);
            Assert.AreEqual(InvertedSideQuest.Stage.Open, quest.CurrentStage, "It never takes the player by itself.");
            Assert.AreEqual(x, X, 0.02f, "It does not pull.");
            Assert.IsFalse(player.ControlLocked, "Control stays with the player.");
            AudioLowPassFilter muffler = Camera.main.GetComponent<AudioLowPassFilter>();
            Assert.IsTrue(muffler != null && muffler.enabled && muffler.cutoffFrequency < 12000f, "The sound is muffled a little beside it.");

            float took = 0f;
            yield return WalkIn(seconds => took = seconds);
            Debug.Log($"[Inverted world] The passage took {took:0.00} s.");
            Assert.That(took, Is.InRange(2f, 3f), "Control is away for two to three seconds.");
            StandsInverted("On arrival.");
            Assert.AreEqual(0f, InvertedHeight, 0.1f, "On the arrival walkway.");
            Assert.Less(player.Facing.x, 0f, "Facing the way the route goes.");
            Assert.AreEqual("CM Inverted Camera", ActiveCamera());
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, Camera.main.transform.eulerAngles.z), 0.5f, "The view has come to rest.");
            Assert.AreEqual(new Vector3(0f, -9.81f, 0f), Physics.gravity, "Only the player's gravity is turned over.");
            yield return WalkLeftTo(149f);
            StandsInverted("After walking.");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Level04Gallery_InvertedWorld_TheWholeRoute_RunsJumpsWallRunsAndSwaps_ThenBackToPlatformE_AndTheShaftIsFinished()
        {
            yield return OpenTheDistortion();
            InvertedSideQuest quest = Inverted();
            Swappable decoy = GalleryCrate(Shaft, "Swap Crate E (decoy)"), b = GalleryCrate(Shaft, "Swap Crate B"), c = GalleryCrate(Shaft, "Swap Crate C"), d = GalleryCrate(Shaft, "Swap Crate D");
            Vector3 decoyAt = decoy.transform.position;
            yield return WalkIn();
            Swappable one = InvertedCrate(1), two = InvertedCrate(2), three = InvertedCrate(3);
            float began = Time.realtimeSinceStartup;

            // Traversal: three gaps.
            yield return JumpLeft(true, 142.5f, 137.6f, 0f, "Gap 1, onto platform 1");
            yield return JumpLeft(true, 134.3f, 129.2f, 0.6f, "Gap 2, up onto platform 2");
            yield return JumpLeft(true, 124.5f, 119.6f, 0f, "Gap 3, onto platform 3");

            // Wall run.
            yield return WallRunLeft(109.5f, 99.4f, 14f, "Wall run 1");

            // Displacement: both gaps are out of reach of a jump, and the crates stand on the overhead surfaces.
            yield return WalkLeftTo(88.8f);
            Assert.AreEqual(15.6f, InvertedFloor - one.Anchor.y, 0.1f, $"Crate 1 rests on its ledge, the other way up. {one.Anchor}");
            Assert.AreEqual(18.2f, InvertedFloor - two.Anchor.y, 0.1f, $"Crate 2 rests on its ledge, the other way up. {two.Anchor}");
            OutOfReach(two, "Crate 2 cannot be taken from the landing.");
            yield return SwapTaken(one, "Crate 1 from the landing.");
            StandsInverted("Ledge 1.");
            yield return WalkLeftTo(79.5f);
            yield return SwapTaken(two, "Crate 2 from ledge 1, a step towards it.");
            StandsInverted("Ledge 2.");
            Assert.AreEqual(14f, InvertedFloor - one.Anchor.y, 0.15f, "Crate 1 rests on the landing the player left.");

            // All three together.
            yield return JumpLeft(true, 72.5f, 67.6f, 17.4f, "Gap 4, onto platform 4");
            yield return WallRunLeft(56.5f, 46.4f, 31.4f, "Wall run 2");
            yield return WalkLeftTo(37.6f);
            yield return SwapTaken(three, "Crate 3, onto the exit ledge.");
            StandsInverted("The exit ledge.");
            Debug.Log($"[Inverted world] The route took {Time.realtimeSinceStartup - began:0.0} s.");

            // The way out.
            Press(keyboard.aKey);
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Passing, 5f);
            yield return WaitRealUntil(() => quest.CurrentStage == InvertedSideQuest.Stage.Completed, 6f);
            Assert.AreEqual(InvertedSideQuest.Stage.Completed, quest.CurrentStage);

            // Still holding left from before the passage must not carry them off the platform.
            yield return WaitReal(0.8f);
            Assert.AreEqual(156.7f, X, 0.1f, "A held direction is not followed until it is let go.");
            yield return ReleaseAll();
            yield return WaitRealUntil(() => !player.ControlLocked, 1f);
            yield return WaitReal(0.4f);
            IsBackInTheShaft("after the route");
            Assert.Less(Vector3.Distance(decoyAt, decoy.transform.position), 0.05f, "The decoy stands where the swap left it.");

            // It closes for good, and the level goes on from here.
            yield return WaitReal(2f);
            Assert.IsFalse(FindNamed("Distortion (in the shaft, on Platform E)").activeSelf, "The distortion is gone.");
            yield return SwapTaken(decoy, "Back to A.");
            yield return SwapTaken(decoy, "And to E again.");
            yield return WaitReal(0.5f);
            Assert.AreEqual(InvertedSideQuest.Stage.Completed, quest.CurrentStage, "It does not open a second time.");
            yield return SwapTaken(decoy, "Back to A once more.");
            yield return StandAt(148.6f, 2.5f);
            yield return SwapTaken(b, "B from A.");
            yield return SwapTaken(c, "C from B.");
            yield return SwapTaken(d, "D from C.");
            yield return RunAndJump(155.9f, 159f, 10.5f);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Level04Gallery_InvertedWorld_TheResetKeyReturnsFromAnywhere_AndTheWayInStaysOpen()
        {
            yield return OpenTheDistortion();
            Swappable decoy = GalleryCrate(Shaft, "Swap Crate E (decoy)"), a = GalleryCrate(Shaft, "Swap Crate A");
            Vector3 decoyAt = decoy.transform.position, aAt = a.transform.position;

            yield return WalkIn();
            yield return PressReset("from the arrival");

            yield return WalkIn();
            Swappable one = InvertedCrate(1);
            yield return WaitReal(0.5f);
            Vector3 oneAt = one.transform.position;
            yield return StandInverted(88.8f, 14f);
            yield return SwapTaken(one, "Crate 1 from the landing.");
            yield return PressReset("from ledge 1, after a swap");

            yield return WalkIn();
            yield return WaitReal(0.5f);
            Assert.AreEqual(153f, X, 0.3f, "A new visit starts at the arrival, wherever the last one got to.");
            Assert.AreEqual(-1, Inverted().Checkpoint);
            Assert.Less(Vector3.Distance(oneAt, one.transform.position), 0.1f, $"A new visit finds the area's crates at their start. {one.transform.position}");
            yield return Tap(keyboard.wKey);
            yield return WaitReal(0.2f);
            Assert.IsFalse(player.IsGrounded, "In the air.");
            yield return PressReset("from mid-air");

            yield return WalkIn();
            yield return StandInverted(112f, 0f);
            Press(keyboard.aKey);
            yield return null;
            Press(keyboard.leftShiftKey);
            yield return WaitRealUntil(() => X <= 109.5f, 4f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => player.IsWallRunning && InvertedHeight > 5f, 4f);
            Assert.IsTrue(player.IsWallRunning, "On the wall.");
            yield return PressReset("from a wall run");

            yield return WalkIn();
            yield return StandInverted(27f, 33f);
            yield return PressReset("from the exit ledge");

            Assert.Less(Vector3.Distance(decoyAt, decoy.transform.position), 0.05f, "The decoy stands where the swap left it.");
            Assert.Less(Vector3.Distance(aAt, a.transform.position), 0.05f, "Crate A never moved.");

            // The normal reset key works as before: it restarts the shaft, and that closes the distortion.
            InvertedSideQuest quest = Inverted();
            yield return Tap(keyboard.rKey);
            yield return WaitReal(0.6f);
            Assert.AreEqual(140.5f, X, 0.3f, "Back at the shaft's start.");
            Assert.AreEqual(InvertedSideQuest.Stage.Closed, quest.CurrentStage, "Closed until the crate is swapped again.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_InvertedWorld_TheSwapGapsCannotBeJumped()
        {
            yield return OpenTheDistortion();
            yield return WalkIn();
            // The last one is jumped as late as the feet allow: the exit ledge reaches 0.5 m further towards the player since 22 Dec.
            foreach (Vector3 gap in new[] { new Vector3(93f, 14f, 88.3f), new Vector3(81.6f, 15.6f, 78.3f), new Vector3(42f, 31.4f, 36.8f) })
            {
                yield return StandInverted(gap.x, gap.y);
                Press(keyboard.aKey);
                yield return null;
                Press(keyboard.leftShiftKey);
                yield return WaitRealUntil(() => X <= gap.z, 4f);
                yield return Tap(keyboard.wKey);
                yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 4f);
                yield return ReleaseAll();
                Assert.IsTrue(FacilityUI.Current.IsReturning, $"A running jump from x {gap.z} falls short. At {player.transform.position}");
                yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && !player.ControlLocked, 8f);
                yield return WaitReal(0.4f);
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_InvertedWorld_AFallGoesUp_AndReturnsToTheLastLanding_FromTheThirdPressRAppearsAndStays_AndRestartGoesToTheSameLanding()
        {
            yield return OpenTheDistortion();
            yield return WalkIn();
            Swappable one = InvertedCrate(1);
            yield return WaitReal(0.5f);
            Vector3 oneAt = one.transform.position;
            TutorialGuide guide = FindNamed("Return Prompt").GetComponent<TutorialGuide>();
            Assert.IsNull(guide.CurrentHint, "Nothing is asked of the player on arriving.");
            int fall = 0;
            Assert.AreEqual(4, Inverted().Checkpoints.Count, "Platform 3 and the three landings after it.");
            // Where the player walks off (x, height), and where they come back to (x): the arrival first, then each landing.
            foreach (Vector3 ledge in new[] { new Vector3(143f, 0f, 153f), new Vector3(109.8f, 0f, 117.5f), new Vector3(88.8f, 14f, 97f), new Vector3(57f, 17.4f, 65.5f), new Vector3(38f, 31.4f, 44.5f) })
            {
                fall++;
                yield return StandInverted(ledge.x, ledge.y);
                float highest = player.transform.position.y;
                Press(keyboard.aKey);
                yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 4f);
                highest = player.transform.position.y - highest;
                yield return ReleaseAll();
                Assert.IsTrue(FacilityUI.Current.IsReturning, $"Walking off at x {ledge.x} is a fall. At {player.transform.position}");
                Assert.Greater(highest, 3f, "The fall goes up.");
                yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && !player.ControlLocked, 8f);
                yield return WaitReal(0.5f);
                StandsInverted("After the return.");
                Assert.AreEqual(ledge.z, X, 0.3f, $"Fall {fall}: back on the last landing reached.");
                Assert.AreEqual(ledge.y, InvertedHeight, 0.1f);
                Assert.AreEqual(fall, Inverted().Falls);
                if (fall < 3)
                {
                    Assert.IsNull(guide.CurrentHint, $"Fall {fall}: not yet.");
                    Assert.IsNull(guide.CurrentHintText);
                }
                else
                {
                    Assert.AreEqual("Press To Return", guide.CurrentHint, $"Fall {fall}: the way back is shown.");
                    Assert.AreEqual("Press R to return", guide.CurrentHintText, "On screen, with its key.");
                    yield return WaitReal(fall == 3 ? 8f : 0.5f);
                    Assert.AreEqual("Press R to return", guide.CurrentHintText, "And it stays.");
                }
            }

            Assert.Less(Vector3.Distance(oneAt, one.transform.position), 0.1f, "The crates are at their start.");

            // An earlier landing does not take the way already made back.
            yield return StandInverted(95f, 14f);
            Assert.AreEqual(3, Inverted().Checkpoint, "Still the last landing.");
            FacilityUI.Current.RestartCheckpoint();
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && !player.ControlLocked && X < 50f, 4f);
            yield return WaitReal(0.4f);
            StandsInverted("Restart Checkpoint stays in the area.");
            Assert.AreEqual(44.5f, X, 0.3f, "On the last landing.");
            Assert.AreEqual(fall, Inverted().Falls, "And is not a fall.");

            // The reset key pressed while a fall is still on its way back is not lost.
            Press(keyboard.aKey);
            yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 6f);
            yield return ReleaseAll();
            yield return Tap(keyboard.rKey);
            yield return ReleaseAll();
            yield return WaitRealUntil(() => Inverted().CurrentStage == InvertedSideQuest.Stage.Open && !player.ControlLocked, 10f);
            Assert.AreEqual(InvertedSideQuest.Stage.Open, Inverted().CurrentStage, "It leads back as soon as the fall is over.");
            yield return WaitReal(0.4f);
            IsBackInTheShaft("after a fall");

            // In the shaft again, the pause menu restarts the shaft. The falls count over every visit, so the prompt is up at once.
            yield return WalkIn();
            yield return WaitReal(0.5f);
            Assert.AreEqual("Press R to return", guide.CurrentHintText, "On the next visit too.");
            ResetOf(Shaft).ResetRoom();
            yield return WaitReal(1f);
            Assert.IsFalse(player.GravityInverted, "Restarting the shaft itself puts the player upright.");
            Assert.AreEqual(140.5f, X, 0.3f, "At the shaft's start.");
            Assert.AreEqual(0f, Feet.y, 0.15f, $"Standing on the lip. {Feet}");
            Assert.IsTrue(player.IsGrounded && !player.ControlLocked);
            Assert.AreEqual(InvertedSideQuest.Stage.Closed, Inverted().CurrentStage);
            Assert.AreEqual("CM Follow Camera", ActiveCamera());
            yield return WaitReal(0.5f);
            Assert.IsFalse(guide.isActiveAndEnabled && guide.CurrentHint == "Press To Return", "Out of the area, the prompt is gone with it.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_SequentialTransfer_ThreeSwapsInOrder_TheGlassStopsEveryJump()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            const string room = "Room 06 Sequential Transfer";
            Transform r = FindNamed(room).transform;
            float x0 = r.position.x, y0 = r.position.y;
            Swappable c1 = GalleryCrate(room, "Swap Crate 1"), c2 = GalleryCrate(room, "Swap Crate 2"), c3 = GalleryCrate(room, "Swap Crate 3");

            // The glass runs from the pit bottom to the ceiling, so no platform can be jumped to.
            yield return StandAt(x0 + 8.3f, y0);
            foreach (Partition p in r.GetComponentsInChildren<Partition>(true))
            {
                Bounds g = p.GetComponent<Collider>().bounds;
                Assert.LessOrEqual(g.min.y, y0 - 15f, $"'{p.name}' reaches into the pit.");
                Assert.GreaterOrEqual(g.max.y, y0 + 11.9f, $"'{p.name}' reaches the ceiling.");
            }

            OutOfReach(c2, "Crate 2 is out of reach from the lip.");
            yield return SwapTaken(c1, "Crate 1 first.");
            OutOfReach(c3, "Crate 3 is out of reach from Platform 1.");
            yield return SwapTaken(c2, "Crate 2 through the first glass.");
            yield return SwapTaken(c3, "Crate 3 through the second glass.");
            yield return RunAndJump(x0 + 27.9f, x0 + 31f, y0);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04Gallery_TheSealedDoorOpensItself_TheProtagonistWalksOn_IntoTheLockdownAnnex()
        {
            yield return Load(LevelGallery);
            yield return WaitForTheLanding();
            DoorOpensItself opens = Object.FindAnyObjectByType<DoorOpensItself>(FindObjectsInactive.Include);
            ScriptedRun walk = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
            Assert.AreEqual(LevelAnnex, walk.NextScene, "On into the Lockdown Annex.");
            Vector3 trigger = opens.transform.position;
            yield return StandAt(trigger.x - 4f, trigger.y - 2f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => opens.Opened && walk.Started, 8f);
            yield return ReleaseAll();
            Assert.IsTrue(opens.Opened, "The sealed door opens by itself.");
            Assert.IsTrue(walk.Started, "The protagonist walks on.");
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == LevelAnnex, 25f);
            Assert.AreEqual(LevelAnnex, SceneManager.GetActiveScene().name, "The Lockdown Annex loads.");
        }


        //==================== LEVEL 5: LOCKDOWN ANNEX =====================
        private static T AnnexPart<T>(string name) where T : Component
        {
            GameObject found = FindNamed(name);
            Assert.NotNull(found, $"The Annex has '{name}'.");
            return found.GetComponent<T>();
        }

        // A room's generated exit door.
        private static AccessDoor AnnexExit(string room)
        {
            foreach (AccessDoor d in FindNamed(room).GetComponentsInChildren<AccessDoor>(true))
            {
                if (d.name == "Exit Door")
                {
                    return d;
                }
            }

            Assert.Fail($"'{room}' has no exit door.");
            return null;
        }

        // A part inside one room or section, by name (rooms reuse names such as "Service Shutter").
        private static T AnnexIn<T>(string room, string name) where T : Component
        {
            foreach (Transform t in FindNamed(room).GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t.GetComponent<T>();
                }
            }

            Assert.Fail($"'{room}' has no '{name}'.");
            return null;
        }

        private IEnumerator UsePanel(ControlPanel panel, string why)
        {
            yield return WaitRealUntil(() => panel.PlayerInReach, 2f);
            Assert.IsTrue(panel.PlayerInReach, $"{why} The panel is in reach. At {player.transform.position}");
            yield return Tap(keyboard.eKey);
            yield return WaitRealUntil(() => panel.IsOn, 1f);
            Assert.IsTrue(panel.IsOn, $"{why} E works the panel. {panel.PromptText}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level05Annex_OpensInThePassage_TheDoorClosesBehind_ExistingSecurityOnly_GreyCrates_NoAmbience()
        {
            yield return Load(LevelAnnex);
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            Assert.AreEqual(7, session.Sections.Count, "A checkpoint per section.");
            Assert.IsTrue(session.Sections[0].Area.Contains(player.transform.position + Vector3.up), $"Starts in the first section. At {player.transform.position}");
            Assert.IsTrue(player.IsGrounded && !player.ControlLocked, "Standing, with control.");
            Assert.IsTrue(ability.SwapAction.enabled, "The swap is there from the start.");
            Assert.IsNull(Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include), "No new tutorial.");

            // The existing security prefabs: three cameras, two pressure pads, three control panels.
            ControlPanel[] panels = Object.FindObjectsByType<ControlPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int pads = 0;
            foreach (ControlPanel p in panels)
            {
                pads += p.Activation == ControlPanel.PanelActivation.Occupied ? 1 : 0;
            }

            Assert.AreEqual(3, Object.FindObjectsByType<SecurityCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "Three cameras.");
            Assert.AreEqual(2, pads, "Two pressure pads.");
            Assert.AreEqual(3, panels.Length - pads, "Three control panels.");
            Assert.AreEqual(1, Object.FindObjectsByType<WallRunSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "One wall run, in the shaft.");

            int crates = 0;
            foreach (Swappable s in Object.FindObjectsByType<Swappable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (s.GetComponent<PlaceholderPlayerController>() != null)
                {
                    continue;
                }

                crates++;
                Assert.AreEqual("ARC_SwapHousing", s.GetComponent<Renderer>().sharedMaterial.name, $"'{s.name}' is the grey crate.");
                Assert.NotNull(s.transform.Find("Frame Top"), $"'{s.name}' is a Swap Housing, with its frame.");
                Assert.AreEqual(1, s.GetComponentsInChildren<Collider>(true).Length, $"'{s.name}': only the box itself is solid, never its frame.");
            }

            Assert.AreEqual(8, crates, "Eight crates.");
            foreach (Partition p in Object.FindObjectsByType<Partition>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.AreEqual("ARC_Glass", p.GetComponent<Renderer>().sharedMaterial.name, $"'{p.name}' is clear glass.");
            }

            foreach (AudioSource a in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Assert.IsFalse(a.loop && a.playOnAwake && a.clip != null, $"'{a.name}' would be ambience.");
            }

            AccessDoor door = AnnexPart<AccessDoor>("Entrance Door (closes behind)");
            Assert.AreEqual(AccessDoor.DoorState.Open, door.State, "Open as they come in from the passage.");
            yield return WalkTo(6f);
            yield return WaitReal(1.5f);
            Assert.IsTrue(door.State == AccessDoor.DoorState.Closed || door.State == AccessDoor.DoorState.Closing, $"It closes behind them. {door.State}");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level05Annex_LockdownEntrance_TheSoffitHides_BeingSeenSlamsTheDoor_AndTheDronesCome()
        {
            yield return Load(LevelAnnex);
            const string room = "Room 01 Lockdown Entrance";
            float x0 = FindNamed(room).transform.position.x;
            SecurityCamera cam = AnnexPart<SecurityCamera>("Security Camera (corridor)");
            AccessDoor exit = AnnexExit(room);
            Assert.AreEqual(AccessDoor.DoorState.Open, exit.State, "The sealed door at the end stands open while nobody is seen.");

            // Under the soffit: a whole sweep goes by without seeing them.
            yield return StandAt(x0 + 27f, 0f);
            bool seen = false;
            float until = Time.realtimeSinceStartup + 7.5f;
            while (Time.realtimeSinceStartup < until)
            {
                seen |= cam.IsSeeing;
                yield return null;
            }

            Assert.IsFalse(seen, "The soffit hides them from the camera for a full sweep.");
            Assert.AreEqual(AccessDoor.DoorState.Open, exit.State, "The door stays open.");

            // In the open: the sweep finds them, the door slams shut and the drones contain them.
            yield return StandAt(x0 + 32f, 0f);
            yield return WaitRealUntil(() => cam.IsAlarmed, 9f);
            Assert.IsTrue(cam.IsAlarmed, $"The sweep finds them. At {player.transform.position}");
            Assert.IsTrue(exit.IsLockedDown, "Being seen locks the door down.");
            yield return WaitRealUntil(() => exit.State == AccessDoor.DoorState.Closed, 3f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, exit.State, "The sealed door slams shut.");
            yield return WaitUntilContained("The corridor camera");
            Assert.AreEqual(x0 + 3f, X, 0.5f, "Back at the room's start.");

            // Past the camera's reach, by the door: it stands open again, and leads on.
            yield return StandAt(x0 + 37.5f, 0f);
            yield return WaitRealUntil(() => exit.State == AccessDoor.DoorState.Open, 8f);
            Assert.AreEqual(AccessDoor.DoorState.Open, exit.State, "After the restart, the door is open again.");
            yield return WalkTo(x0 + 42f);
            Assert.Greater(X, x0 + 41f, "Through into the control room.");
        }

        private IEnumerator WaitUntilContained(string who)
        {
            yield return WaitRealUntil(() => FacilityUI.Current.MessageText == "CONTAINED", 12f);
            Assert.AreEqual("CONTAINED", FacilityUI.Current.MessageText, $"{who}: the drones contain them.");
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && !FacilityUI.Current.IsCutscene && player.enabled && !player.ControlLocked && player.IsGrounded, 10f);
            Assert.IsTrue(player.enabled && !player.ControlLocked && !FacilityUI.Current.IsCutscene, $"{who}: control comes back. {Describe()}");
        }

        // Being detected means the same at every security camera from Level 3 on: the breach, a few steps on, the drones from
        // both sides, CONTAINED, and the room from its start. In Levels 5 and 6 detection takes longer than in Level 3.
        [UnityTest, Timeout(300000)]
        public IEnumerator SecurityBreach_EveryCameraOfLevels05And06_SendsTheDrones_AsInTheObservationSection()
        {
            var places = new (string scene, string camera, Vector3 feet, float restartX)[]
            {
                (LevelAnnex, "Security Camera (corridor)", new Vector3(31f, 0f, 0f), 3f),
                (LevelAnnex, "Security Camera (way out)", new Vector3(67f, 0f, 0f), 44f),
                (LevelAnnex, "Security Camera (over the pad)", new Vector3(187f, 15f, 0f), 178f),
                (Level06, "Core Eye (security camera)", new Vector3(82f, 12f, 0f), 66.5f),
            };
            float[] turned = { 140.2f, 125.5f, 234.5f, 219.8f };
            string loaded = null;
            foreach (var place in places)
            {
                if (loaded != place.scene)
                {
                    yield return Load(place.scene);
                    loaded = place.scene;
                }

                if (place.scene == Level06)
                {
                    ShowAllRooms();
                    yield return SkipTheCoreMemory(Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include));
                }

                SecurityCamera cam = FindNamed(place.camera).GetComponent<SecurityCamera>();
                int cameras = Object.FindObjectsByType<SecurityCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                ObservationSectionSequence[] breaches = Object.FindObjectsByType<ObservationSectionSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Assert.AreEqual(cameras, breaches.Length, $"{place.scene}: one breach for every camera.");
                ObservationSectionSequence breach = breaches.Single(b => b.name.Contains(place.camera));
                Transform[] drones = FindNamed("Security Drones (interception)").GetComponentsInChildren<SecurityDrone>(true).Select(d => d.transform).ToArray();
                Transform[] models = drones.Select(d => d.GetComponentsInChildren<Transform>(true).First(m => m.name == "Facility Drone")).ToArray();
                Vector3[] homes = drones.Select(d => d.position).ToArray();
                Assert.AreEqual(4, drones.Length, "Two behind and two ahead.");
                Assert.Greater(cam.DetectionSeconds, 1.2f, $"{place.camera}: detection takes longer than in Level 3 (1 s).");

                StandOnFeet(place.feet);
                float seenSince = -1f, took = 0f;
                yield return WaitRealUntil(() =>
                {
                    seenSince = cam.IsSeeing ? seenSince < 0f ? Time.time : seenSince : -1f;
                    took = cam.IsAlarmed ? Time.time - seenSince : took;
                    return cam.IsAlarmed;
                }, 16f);
                Assert.IsTrue(cam.IsAlarmed, $"{place.camera} finds them.");
                Assert.Greater(took, 1.2f, $"{place.camera}: only after a moment in view.");
                yield return WaitRealUntil(() => breach.Stage == "Interception", 6f);
                Assert.AreEqual("Interception", breach.Stage, $"{place.camera}: the drones come.");
                Assert.AreEqual("SECURITY BREACH.", FacilityUI.Current.MessageText);
                Assert.IsTrue(FacilityUI.Current.IsCutscene && !player.enabled, "Control is taken.");
                yield return WaitReal(2.7f);
                Vector3 at = player.transform.position;
                Assert.AreEqual(2, drones.Count(d => d.position.x < at.x - 1.5f && Vector3.Distance(d.position, at) < 6f), $"{place.camera}: two from behind.");
                Assert.AreEqual(2, drones.Count(d => d.position.x > at.x + 1.5f && Vector3.Distance(d.position, at) < 6f), $"{place.camera}: two from ahead.");
                foreach (Transform d in drones)
                {
                    Vector3 view = Camera.main.WorldToViewportPoint(d.position);
                    Assert.IsTrue(view.x > 0f && view.x < 1f && view.y > 0f && view.y < 1f, $"{place.camera}: '{d.name}' is in the frame, at {view}.");
                }

                for (int i = 0; i < models.Length; i++)
                {
                    Assert.AreEqual(0f, Mathf.DeltaAngle(turned[i], models[i].eulerAngles.y), 0.5f, $"'{drones[i].name}' keeps the way it was turned.");
                }

                yield return WaitUntilContained(place.camera);
                Assert.AreEqual(place.restartX, X, 0.6f, $"{place.camera}: the room starts again.");
                Assert.IsTrue(cam.IsActive && !cam.IsAlarmed, $"{place.camera} watches again.");
                for (int i = 0; i < drones.Length; i++)
                {
                    Assert.Less(Vector3.Distance(homes[i], drones[i].position), 0.1f, "The drones are away again.");
                }

                // A camera that its panel switched off stays off through a restart.
                cam.SetPowered(false);
                RoomReset.FindContaining(player.transform.position).ResetRoom();
                yield return WaitReal(0.3f);
                Assert.IsFalse(cam.IsActive, $"{place.camera}: switched off, it stays off.");
                cam.SetPowered(true);
            }
        }

        private void StandOnFeet(Vector3 feet)
        {
            Teleport(feet + Vector3.up * 1.05f);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level05Annex_EveryAlert_ShowsTheBreachOnce_AndNothingElseIsWritten()
        {
            yield return Load(LevelAnnex);
            float x0 = FindNamed("Room 01 Lockdown Entrance").transform.position.x;
            SecurityCamera cam = AnnexPart<SecurityCamera>("Security Camera (corridor)");
            for (int alert = 1; alert <= 3; alert++)
            {
                yield return StandAt(x0 + 32f, 0f);
                int shown = 0;
                bool wasShown = false, returned = false;
                float until = Time.realtimeSinceStartup + 25f;
                while (Time.realtimeSinceStartup < until && !(returned && !FacilityUI.Current.IsReturning && !player.ControlLocked))
                {
                    bool showing = FacilityUI.Current.MessageText == "SECURITY BREACH.";
                    shown += showing && !wasShown ? 1 : 0;
                    wasShown = showing;
                    returned |= FacilityUI.Current.IsReturning;
                    Assert.AreEqual(string.Empty, cam.AlarmText, "Nothing is written at the camera itself.");
                    yield return null;
                }

                Assert.IsTrue(returned, $"Alert {alert}: it ends in a containment.");
                Assert.AreEqual(1, shown, $"Alert {alert}: SECURITY BREACH is shown once.");
                yield return WaitReal(0.5f);
                Assert.AreNotEqual("SECURITY BREACH.", FacilityUI.Current.MessageText, $"Alert {alert}: and it is gone with the restart.");
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level05Annex_SurveillanceControlRoom_OneSwapThroughTheGlass_ThePanelTurnsTheCameraOff_AndOpensTheDoor()
        {
            yield return Load(LevelAnnex);
            const string room = "Room 02 Surveillance Control Room";
            float x0 = FindNamed(room).transform.position.x;
            Swappable crate = GalleryCrate(room, "Swap Crate (beyond the glass)");
            SecurityCamera cam = AnnexPart<SecurityCamera>("Security Camera (way out)");
            ControlPanel panel = AnnexPart<ControlPanel>("Control Panel (camera and door)");
            AccessDoor exit = AnnexExit(room);

            yield return StandAt(x0 + 10.5f, 0f);
            Partition glass = FindNamed(room).GetComponentInChildren<Partition>(true);
            Bounds g = glass.GetComponent<Collider>().bounds;
            Assert.IsTrue(g.min.y <= 0.1f && g.max.y >= 7.9f, $"The glass runs floor to ceiling. {g.min.y}..{g.max.y}");
            Assert.IsTrue(cam.IsActive && exit.State == AccessDoor.DoorState.Closed, "The camera watches the way out; the door is shut.");
            Press(keyboard.dKey);
            yield return WaitReal(1.2f);
            yield return ReleaseAll();
            Assert.Less(X, x0 + 12f, "The glass stops the walk.");

            yield return SwapTaken(crate, "One swap through the glass.");
            yield return WalkTo(x0 + 19.3f);
            yield return UsePanel(panel, "The control side.");
            Assert.IsFalse(cam.IsActive, "The panel switches the camera off.");
            yield return WaitRealUntil(() => exit.State == AccessDoor.DoorState.Open, 5f);
            Assert.AreEqual(AccessDoor.DoorState.Open, exit.State, "And the security door opens.");
            yield return WalkTo(x0 + 31f);
            Assert.Greater(X, x0 + 30f, "On into the pressure lock.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level05Annex_PressureLock_ThePadHoldsTheShutter_SwappingFromThePadLeavesTheCrateOnIt_ThePanelUnlocksTheWayOn()
        {
            yield return Load(LevelAnnex);
            const string room = "Room 03 Pressure Lock";
            float x0 = FindNamed(room).transform.position.x;
            Swappable crate = GalleryCrate(room, "Swap Crate (on the alcove)");
            ControlPanel pad = AnnexIn<ControlPanel>(room, "Pressure Pad (shutter)");
            // The user swapped the Service Shutter for a Security Door on 21 Dec 2026: the one the pad drives, 14 m into the room.
            AccessDoor shutter = null;
            foreach (AccessDoor door in FindNamed(room).GetComponentsInChildren<AccessDoor>(true))
            {
                if (Mathf.Abs(door.transform.position.x - (x0 + 14f)) < 0.5f)
                {
                    shutter = door;
                }
            }

            Assert.NotNull(shutter, "The pressure lock has its door.");
            ControlPanel panel = AnnexPart<ControlPanel>("Control Panel (door)");
            AccessDoor exit = AnnexExit(room);

            // The pad raises the shutter only while something stands on it.
            yield return StandAt(x0 + 3f, 0f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, shutter.State, "Shut on arrival.");
            yield return WalkTo(x0 + 5.8f);
            yield return WaitRealUntil(() => shutter.State == AccessDoor.DoorState.Open, 4f);
            Assert.AreEqual(AccessDoor.DoorState.Open, shutter.State, "Standing on the pad raises the shutter.");
            yield return StandAt(x0 + 3f, 0f);
            yield return WaitRealUntil(() => shutter.State == AccessDoor.DoorState.Closed, 4f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, shutter.State, "Off the pad, it comes down again.");

            // The alcove is too high to climb.
            yield return StandAt(x0 + 8.4f, 0f);
            Press(keyboard.dKey);
            yield return null;
            yield return Tap(keyboard.wKey);
            yield return WaitReal(1.2f);
            yield return ReleaseAll();
            Assert.Less(X, x0 + 10f, $"The alcove stops them. At {player.transform.position}");

            // From the pad: the crate drops onto the pad, the protagonist stands on the alcove.
            yield return StandAt(x0 + 6f, 0f);
            yield return WaitRealUntil(() => shutter.State == AccessDoor.DoorState.Open, 4f);
            yield return SwapTaken(crate, "From the pad to the alcove.");
            yield return WaitReal(1.5f);
            Assert.IsTrue(pad.IsOccupied, "The crate holds the pad.");
            Assert.AreEqual(AccessDoor.DoorState.Open, shutter.State, "So the shutter stays up.");
            yield return WalkTo(x0 + 18.8f);
            Assert.Greater(X, x0 + 15f, "Down from the alcove and under the shutter.");
            yield return UsePanel(panel, "Past the shutter.");
            yield return WaitRealUntil(() => exit.State == AccessDoor.DoorState.Open, 5f);
            Assert.AreEqual(AccessDoor.DoorState.Open, exit.State, "The panel unlocks the way on.");
            yield return WalkTo(x0 + 29f);
            Assert.Greater(X, x0 + 28f, "On into the transfer gallery.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level05Annex_GlassTransferGallery_TwoTerracesBehindGlass_ASwapThroughEach_AFallRestarts()
        {
            yield return Load(LevelAnnex);
            const string room = "Room 04 Glass Transfer Gallery";
            float x0 = FindNamed(room).transform.position.x;
            Swappable c1 = GalleryCrate(room, "Swap Crate 1"), c2 = GalleryCrate(room, "Swap Crate 2");
            Vector3 c1Home = c1.transform.position;

            yield return StandAt(x0 + 8f, 0f);
            foreach (Partition p in FindNamed(room).GetComponentsInChildren<Partition>(true))
            {
                Bounds g = p.GetComponent<Collider>().bounds;
                Assert.LessOrEqual(g.min.y, -11.9f, $"'{p.name}' reaches into the pit.");
                Assert.GreaterOrEqual(g.max.y, 15.9f, $"'{p.name}' reaches the ceiling.");
            }

            OutOfReach(c2, "The upper terrace's crate is out of reach from the floor.");
            yield return SwapTaken(c1, "Through the first glass onto the first terrace.");

            // Walking back off the terrace is a fall into the pit, and the fall restarts the gallery.
            Press(keyboard.aKey);
            yield return WaitReal(1.2f);
            yield return ReleaseAll();
            // As in the Displacement Gallery, after a fall this deep the controller carries the fall into the return and
            // slides the player a couple of metres back from the entry while the screen is dark; they land inside the room.
            yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 4f);
            Assert.IsTrue(FacilityUI.Current.IsReturning, "The fall restarts the gallery.");
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && player.IsGrounded && !player.ControlLocked, 8f);
            yield return WaitReal(0.6f);
            Assert.That(X, Is.InRange(x0 + 0.6f, x0 + 8.5f), $"Back on the near floor, inside the room. At {player.transform.position}");
            Assert.AreEqual(0f, Feet.y, 0.3f, $"Standing on the floor. Feet {Feet}");
            Assert.Less(Vector3.Distance(c1Home, c1.transform.position), 0.3f, $"Crate 1 is back on its terrace. At {c1.transform.position}");

            yield return StandAt(x0 + 8f, 0f);
            yield return SwapTaken(c1, "The first terrace again.");
            yield return WalkTo(x0 + 19.2f);
            yield return SwapTaken(c2, "Through the second glass onto the upper terrace.");
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X > x0 + 31f && player.IsGrounded, 6f);
            yield return ReleaseAll();
            yield return WaitReal(0.6f);
            Assert.AreEqual(0f, Feet.y, 0.3f, $"Down on the far floor. Feet {Feet}");
            Assert.Greater(X, x0 + 30f, "Past the pit.");
        }

        // The gaps of the transfer gallery and the shaft burn since 22 Dec, with the same fire as the pits of the first levels.
        [UnityTest, Timeout(120000)]
        public IEnumerator Level05Annex_TheThreeGapsBurn_InViewFromTheEdge_AndFallingIntoTheFlamesRestartsTheRoom()
        {
            yield return Load(LevelAnnex);
            float gallery = FindNamed("Room 04 Glass Transfer Gallery").transform.position.x;
            float shaft = FindNamed("Room 05 Vertical Lockdown Shaft (assembled)").transform.position.x;
            var gaps = new (string fire, string hazard, Vector3 edge)[]
            {
                ("Pit Fire 1 (before terrace 1)", "Pit Hazard", new Vector3(gallery + 8f, 0f, 0f)),
                ("Pit Fire 2 (before terrace 2)", "Pit Hazard", new Vector3(gallery + 19f, 3f, 0f)),
                ("Pit Fire (the drop)", "Drop Hazard", new Vector3(shaft + 14f, 5.5f, 0f))
            };

            Assert.AreEqual(gaps.Length, Object.FindObjectsByType<PitFire>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "Each gap burns once.");
            foreach ((string fireName, string hazardName, Vector3 edge) in gaps)
            {
                PitFire fire = AnnexPart<PitFire>(fireName);
                TraversalHazard hazard = AnnexPart<TraversalHazard>(hazardName);
                Vector3 floor = fire.transform.position;
                Assert.Less(Vector3.Distance(Vector3.one, fire.transform.lossyScale), 0.01f, $"'{fireName}' stands at its own size.");
                Assert.AreEqual(0, fire.GetComponentsInChildren<Collider>(true).Length, $"'{fireName}' only shows the danger.");
                Assert.AreEqual(0, fire.GetComponentsInChildren<AudioSource>(true).Length, $"'{fireName}' is silent.");

                yield return StandAt(edge.x, edge.y);
                yield return WaitReal(1.5f);
                Vector3 top = Camera.main.WorldToViewportPoint(new Vector3(floor.x, floor.y + fire.FlameHeight * 0.85f, 0f));
                Assert.That(top.y, Is.InRange(0.03f, 0.6f), $"'{fireName}' burns in view from the edge. {top}");
                Assert.That(top.x, Is.InRange(0.05f, 0.95f), $"'{fireName}' burns in view from the edge. {top}");

                int hits = hazard.Hits;
                TeleportToFeet(new Vector3(floor.x, edge.y + 0.5f, 0f));
                yield return WaitRealUntil(() => hazard.Hits > hits, 4f);
                Assert.AreEqual(hits + 1, hazard.Hits, $"'{fireName}': the flames send them back, once.");
                Assert.That(Feet.y, Is.InRange(floor.y, floor.y + fire.FlameHeight), $"'{fireName}': caught inside the flames, not above or below them.");
                yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 1f);
                yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && player.IsGrounded && !player.ControlLocked, 8f);
                yield return WaitReal(0.4f);
                Assert.IsTrue(player.IsGrounded, $"'{fireName}': standing again. At {player.transform.position}");
                Assert.Greater(Mathf.Abs(X - floor.x), 3f, $"'{fireName}': back at the room's start. At {player.transform.position}");
            }
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator Level05Annex_VerticalShaft_StepsThenACrate_ASwapThroughTheGlass_TheOnlyWallRun_ThenStraightOnIntoTheCore()
        {
            yield return Load(LevelAnnex);
            const string shaft = "Room 05 Vertical Lockdown Shaft (assembled)";
            float s0 = FindNamed(shaft).transform.position.x;
            Swappable k1 = GalleryCrate(shaft, "Swap Crate 1 (first landing)"), k2 = GalleryCrate(shaft, "Swap Crate 2 (run up deck)");
            float core = FindNamed("Room 06 Lockdown Control Core").transform.position.x;

            // From the floor under it, the first landing hides its own crate.
            yield return StandAt(s0 + 10.5f, 0f);
            yield return SwapRefused(k1, SwapRejection.LineOfSightBlocked, "The landing hides its crate from below.");

            // The first ascent: two steps to jump, then the crate from the top step.
            yield return StandAt(s0 + 1.5f, 0f);
            yield return RunAndJump(s0 + 3.1f, s0 + 4f, 1.5f);
            yield return WalkTo(s0 + 5.2f);
            yield return RunAndJump(s0 + 5.5f, s0 + 6.5f, 3f);
            OutOfReach(k2, "The deck's crate is out of reach from the steps.");
            yield return SwapTaken(k1, "The first landing, from the top step.");

            // The glass stops the walk; the swap through it is the only way on to the deck.
            Press(keyboard.dKey);
            yield return WaitReal(1.5f);
            yield return ReleaseAll();
            Assert.Less(X, s0 + 15f, "The glass stops them on the landing.");
            yield return SwapTaken(k2, "Through the glass onto the run up deck.");

            // The second ascent: the only wall run in the level, up the curved wall to the final landing.
            yield return HoldRun();
            yield return WaitRealUntil(() => player.IsWallRunning, 5f);
            Assert.IsTrue(player.IsWallRunning, $"Running into the curved wall becomes a wall run. At {player.transform.position}");
            yield return WaitRealUntil(() => !player.IsWallRunning && player.IsGrounded, 8f);
            yield return ReleaseAll();
            yield return WaitReal(0.5f);
            Assert.AreEqual(15f, Feet.y, 0.3f, $"Up on the final landing. Feet {Feet}");
            yield return WalkTo(core + 4f);
            Assert.Greater(X, core + 3f, "Nothing shuts the way on: straight through into the control core.");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator Level05Annex_ControlCore_AStepOntoThePadAndASwapGetPastTheCamera_TheLastPanelEndsTheLockdown()
        {
            yield return Load(LevelAnnex);
            const string room = "Room 06 Lockdown Control Core";
            Transform r = FindNamed(room).transform;
            float x0 = r.position.x, y0 = r.position.y;
            Swappable k1 = GalleryCrate(room, "Swap Crate 1 (beyond the shutter)"), k2 = GalleryCrate(room, "Swap Crate 2 (control platform)");
            SecurityCamera cam = AnnexPart<SecurityCamera>("Security Camera (over the pad)");
            ControlPanel pad = AnnexIn<ControlPanel>(room, "Pressure Pad (shutter)");
            AccessDoor shutter = AnnexIn<AccessDoor>(room, SecurityDoor06);
            ControlPanel panel = AnnexPart<ControlPanel>("Control Panel (lockdown off)");
            AccessDoor exit = AnnexExit(room);
            GameObject lighting = FindNamed("Security Lighting (amber)"), systems = FindNamed("Core Systems (running)");

            // The shut shutter hides the crate beyond it.
            yield return StandAt(x0 + 13.5f, y0);
            yield return SwapRefused(k1, SwapRejection.LineOfSightBlocked, "The shutter hides the crate beyond it.");

            // On the pad, right under the camera: the sweep passes over them, too quickly to detect them, and the shutter rises.
            yield return StandAt(x0 + 16f, y0);
            yield return WaitRealUntil(() => cam.IsSeeing, 9f);
            Assert.IsTrue(cam.IsSeeing, "The sweep passes over the pad.");
            yield return WaitRealUntil(() => !cam.IsSeeing && shutter.State == AccessDoor.DoorState.Open, 10f);
            Assert.AreEqual(AccessDoor.DoorState.Open, shutter.State, "The pad raises the shutter.");
            Assert.IsFalse(cam.IsAlarmed, "A pass of the sweep is not a detection.");

            // With it up: a swap through the doorway, the crate onto the pad, the protagonist beyond the shutter.
            yield return SwapTaken(k1, "Through the open shutter.");
            yield return WaitReal(0.6f);
            Assert.IsTrue(pad.IsOccupied, "The crate now holds the pad.");

            // Up onto the console, and a swap through the glass to the control platform.
            yield return RunAndJump(x0 + 22.2f, x0 + 23.1f, y0 + 1.5f);
            yield return SwapTaken(k2, "Through the glass onto the control platform.");
            yield return WalkTo(x0 + 32.8f);
            Assert.IsTrue(lighting.activeSelf && systems.activeSelf && cam.IsActive, "Lockdown: amber lights, systems and camera running.");
            yield return UsePanel(panel, "The last panel.");
            yield return WaitReal(0.3f);
            Assert.IsFalse(cam.IsActive, "The camera goes off.");
            Assert.IsFalse(lighting.activeSelf, "The amber security lighting goes off.");
            Assert.IsFalse(systems.activeSelf, "The systems go off.");
            yield return WaitRealUntil(() => exit.State == AccessDoor.DoorState.Open, 5f);
            Assert.AreEqual(AccessDoor.DoorState.Open, exit.State, "The exit opens.");
            yield return WalkTo(x0 + 47f);
            Assert.Greater(X, x0 + 46f, "Out of the core.");
        }

        private const string SecurityDoor06 = "Security Door (held by the pad)";

        [UnityTest, Timeout(400000)]
        public IEnumerator Level05Annex_ControlCore_RunningJumpingOrSlidingOffThePad_NeverBeatsTheDoor()
        {
            yield return Load(LevelAnnex);
            const string room = "Room 06 Lockdown Control Core";
            Transform r = FindNamed(room).transform;
            float x0 = r.position.x, y0 = r.position.y;
            ControlPanel pad = AnnexIn<ControlPanel>(room, "Pressure Pad (shutter)");
            AccessDoor door = AnnexIn<AccessDoor>(room, SecurityDoor06);
            SecurityCamera cam = AnnexPart<SecurityCamera>("Security Camera (over the pad)");
            cam.DetectionSeconds = 99f;    // The door alone is tested here: waiting beside the pad would bring the drones.
            Collider slab = door.GetComponent<Collider>();
            float doorX = door.transform.position.x;
            float padEnd = pad.transform.position.x + 0.8f;
            int usualRate = Application.targetFrameRate;
            var failures = new List<string>();

            // From a stand on the pad with the door fully up, then at full speed across the pad: running, jumping and
            // sliding. Once at the usual frame rate and once at half of it, as on a slower computer.
            foreach (int rate in new[] { 60, 30 })
            {
                Application.targetFrameRate = rate;
                foreach (string way in new[] { "run", "jump", "slide", "run in", "run in and jump", "run in and slide" })
                {
                    bool runIn = way.StartsWith("run in");
                    yield return StandAt(x0 + 16f, y0);
                    yield return WaitRealUntil(() => !cam.IsSeeing && door.State == AccessDoor.DoorState.Open, 12f);
                    if (door.State != AccessDoor.DoorState.Open)
                    {
                        failures.Add($"{way} at {rate}: standing on the pad did not raise the door");
                        continue;
                    }

                    if (runIn)
                    {
                        yield return StandAt(x0 + 8f, y0);
                        yield return WaitRealUntil(() => !cam.IsSeeing && door.State == AccessDoor.DoorState.Closed, 6f);
                    }

                    float leftAt = -1f, shutAt = -1f, margin = float.NaN;
                    bool acted = !way.Contains("jump") && !way.Contains("slide"), slid = false, opened = false;
                    yield return HoldRun();
                    float until = Time.realtimeSinceStartup + (runIn ? 4f : 2.5f);
                    while (Time.realtimeSinceStartup < until)
                    {
                        if (!acted && X > padEnd - 0.3f)
                        {
                            acted = true;
                            UnityEngine.InputSystem.Controls.KeyControl key = way.Contains("jump") ? keyboard.wKey : keyboard.sKey;
                            Press(key);
                            yield return null;
                            Release(key);
                        }

                        // How far the player still is from the door when it has come down low enough to stop them.
                        slid |= player.IsSliding;
                        Bounds body = player.GetComponent<Collider>().bounds;
                        opened |= slab.bounds.min.y > y0 + 2f;
                        if (float.IsNaN(margin) && leftAt > 0f && opened && slab.bounds.min.y < body.max.y)
                        {
                            margin = slab.bounds.min.x - body.max.x;
                        }

                        leftAt = leftAt < 0f && X > padEnd ? Time.time : leftAt;
                        shutAt = shutAt < 0f && leftAt > 0f && door.State == AccessDoor.DoorState.Closed ? Time.time : shutAt;
                        yield return null;
                    }

                    yield return ReleaseAll();
                    Debug.Log($"[Measure] L05 pad, {way} at {rate} fps: shut {shutAt - leftAt:F2} s after leaving the pad, with {margin:F2} m to spare; the player ends at {X - doorX:F2} m; opened {opened}, slid {slid}");
                    if (X >= doorX || !player.IsGrounded || way.Contains("slide") && !slid)
                    {
                        failures.Add($"{way} at {rate}: at {player.transform.position}, door {door.State} at {doorX:F1}, slid {slid}, {Describe()}");
                    }
                }
            }

            Application.targetFrameRate = usualRate;
            Assert.IsEmpty(failures, "The door shuts first, whichever way the pad is left. " + string.Join(" | ", failures));
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level05Annex_TheLargeDoorOpensItself_TheProtagonistWalksOn_IntoTheCentralCore()
        {
            yield return Load(LevelAnnex);
            DoorOpensItself opens = AnnexPart<DoorOpensItself>("Annex Door Opens Itself");
            ScriptedRun walk = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
            Assert.AreEqual(Level06, walk.NextScene, "On into the Central Core.");
            Assert.AreEqual("ACCESSING SECTOR", walk.LoadingMessage);
            Vector3 trigger = opens.transform.position;
            yield return StandAt(trigger.x - 4f, trigger.y - 2f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => opens.Opened && walk.Started, 8f);
            yield return ReleaseAll();
            Assert.IsTrue(opens.Opened, "The large door opens by itself.");
            Assert.IsTrue(walk.Started, "The protagonist walks on.");
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level06, 25f);
            Assert.AreEqual(Level06, SceneManager.GetActiveScene().name, "The Central Core loads.");
        }

        // The same way out as a player takes it: from the control core's exit, walking, running, and jumping over either
        // of the two places that start something. Whichever way, the door opens and the Central Core follows.
        [UnityTest, Timeout(400000)]
        public IEnumerator Level05Annex_TheWayOut_WorksHoweverTheyComeIn_AndTheCentralCoreHandsControlOver()
        {
            var failures = new List<string>();
            foreach (string way in new[] { "walk", "run", "jump all the way" })
            {
                yield return Load(LevelAnnex);
                DoorOpensItself opens = AnnexPart<DoorOpensItself>("Annex Door Opens Itself");
                ScriptedRun walk = Object.FindAnyObjectByType<ScriptedRun>(FindObjectsInactive.Include);
                float floor = 15f;
                yield return StandAt(224f, floor);
                Press(keyboard.dKey);
                if (way != "walk")
                {
                    yield return HoldRun();
                }

                float started = Time.realtimeSinceStartup, highest = 0f;
                bool jumping = false;
                while (Time.realtimeSinceStartup - started < 16f && !walk.Started)
                {
                    bool jump = player.IsGrounded && way == "jump all the way" && X > 228f;
                    if (jump != jumping)
                    {
                        jumping = jump;
                        if (jump) Press(keyboard.wKey); else Release(keyboard.wKey);
                    }

                    highest = Mathf.Max(highest, player.transform.position.y - floor);
                    yield return null;
                }

                float took = Time.realtimeSinceStartup - started, at = X;
                yield return ReleaseAll();
                float from = Time.realtimeSinceStartup;
                yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level06, 25f);
                float load = Time.realtimeSinceStartup - from;
                Debug.Log($"[Measure] L05 way out, {way}: ending started {walk != null && walk.Started} at x {at:F1} after {took:F1} s, highest {highest:F1} m, next level {load:F1} s later");
                if (SceneManager.GetActiveScene().name != Level06)
                {
                    failures.Add($"{way}: still in the Annex at x {at:F1}, door opened {opens.Opened}");
                    continue;
                }

                yield return null;
                Gather();
                yield return WaitRealUntil(() => !FacilityUI.Current.IsArriving, 10f);
                WalkIn arrival = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
                Assert.IsTrue(arrival != null && arrival.Played, $"{way}: the Central Core opens on them walking in.");
                Assert.Less(X, 0f, $"{way}: from the passage.");
                yield return WaitForTheWalkIn();
                AccessDoor behind = FindNamed("Entrance Door (closes behind)").GetComponent<AccessDoor>();
                Assert.IsTrue(behind.State == AccessDoor.DoorState.Closed || behind.State == AccessDoor.DoorState.Closing, $"{way}: the gate shuts behind them. {behind.State}");
                yield return WaitRealUntil(() => player.enabled && player.IsGrounded && !player.ControlLocked && !FacilityUI.Current.IsCutscene, 10f);
                float before = X;
                Press(keyboard.dKey);
                yield return WaitReal(1f);
                yield return ReleaseAll();
                if (X < before + 1f || player.transform.position.y < 0f)
                {
                    failures.Add($"{way}: no control in the Central Core, at {player.transform.position}, {Describe()}");
                }
            }

            Assert.IsEmpty(failures, string.Join(" | ", failures));
        }

        //==================== THE RECURRING FIGURE =====================
        // The silhouette from the Observation Section is seen once more in the Displacement Gallery and once in the
        // Lockdown Annex. Each test plays the real route to the sighting, walking and then running.
        [UnityTest, Timeout(150000)]
        public IEnumerator Level04Gallery_TheFigureIsSeenAcrossTheLastGap_StandsStill_FadesOnce_AndStaysGone()
        {
            foreach (bool run in new[] { false, true })
            {
                yield return Load(LevelGallery);
                yield return WaitForTheLanding();
                const string room = "Room 06 Sequential Transfer";
                Transform r = FindNamed(room).transform;
                yield return StandAt(r.position.x + 8.3f, r.position.y);
                yield return SwapTaken(GalleryCrate(room, "Swap Crate 1"), "Crate 1.");
                yield return SwapTaken(GalleryCrate(room, "Swap Crate 2"), "Crate 2.");
                yield return SwapTaken(GalleryCrate(room, "Swap Crate 3"), "Crate 3.");
                yield return TheFigureIsSeenAndFades(run, new[] { r.position.x + 27.9f }, r.position.x + 53f);
            }
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator Level05Annex_TheFigureIsSeenInTheShaft_StandsStill_FadesOnce_AndStaysGone()
        {
            foreach (bool run in new[] { false, true })
            {
                yield return Load(LevelAnnex);
                const string room = "Room 04 Glass Transfer Gallery";
                float x0 = FindNamed(room).transform.position.x;
                yield return StandAt(x0 + 8f, 0f);
                yield return SwapTaken(GalleryCrate(room, "Swap Crate 1"), "The first terrace.");
                yield return WalkTo(x0 + 19.2f);
                yield return SwapTaken(GalleryCrate(room, "Swap Crate 2"), "The upper terrace.");
                yield return TheFigureIsSeenAndFades(run, new[] { 138f, 141f }, 144.5f);
            }
        }

        // Keeps going to endX, jumping at the given places, and watches the figure through the gameplay camera.
        private IEnumerator TheFigureIsSeenAndFades(bool run, float[] jumps, float endX)
        {
            ObservedFigure[] all = Object.FindObjectsByType<ObservedFigure>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(1, all.Length, "One sighting in the level.");
            ObservedFigure figure = all[0];
            Assert.IsEmpty(figure.GetComponentsInChildren<Collider>(true), "Nothing to touch or bump into.");
            Transform[] bones = figure.GetComponentsInChildren<Transform>(true);
            var stood = new Vector3[bones.Length];
            SkinnedMeshRenderer body = figure.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Assert.AreEqual(1f, figure.Presence, 0.001f, "Before the player arrives the figure is simply there.");

            float seenAt = -1f, fadeAt = -1f, goneAt = -1f, seenX = 0f, fadeX = 0f, goneX = 0f, jumpedAt = -1f, moved = 0f;
            int jump = 0;
            float limit = Time.realtimeSinceStartup + 15f;
            if (run)
            {
                yield return HoldRun();
            }
            else
            {
                Press(keyboard.dKey);
            }

            while ((X < endX || goneAt < 0f) && Time.realtimeSinceStartup < limit)
            {
                float now = Time.realtimeSinceStartup;
                if (jump < jumps.Length && X >= jumps[jump] && player.IsGrounded)
                {
                    jump++;
                    jumpedAt = now;
                    Press(keyboard.wKey);
                }
                else if (jumpedAt > 0f && now > jumpedAt + 0.2f)
                {
                    jumpedAt = -1f;
                    Release(keyboard.wKey);
                }

                Vector3 view = Camera.main.WorldToViewportPoint(figure.transform.position + Vector3.up * 0.9f);
                if (seenAt < 0f && view.z > 0f && view.x > 0.02f && view.x < 0.98f && view.y > 0.02f && view.y < 0.98f)
                {
                    seenAt = now;
                    seenX = X;
                    Assert.IsTrue(body.isVisible, "Drawn as it comes into view.");
                    for (int i = 0; i < bones.Length; i++)
                    {
                        stood[i] = bones[i].position;
                    }
                }

                for (int i = 0; seenAt >= 0f && i < bones.Length; i++)
                {
                    moved = Mathf.Max(moved, Vector3.Distance(stood[i], bones[i].position));
                }

                if (fadeAt < 0f && figure.Presence < 1f)
                {
                    fadeAt = now;
                    fadeX = X;
                }

                if (goneAt < 0f && figure.Gone)
                {
                    goneAt = now;
                    goneX = X;
                }

                // Past the sighting: stop there and let the fade finish.
                if (X >= endX)
                {
                    yield return ReleaseAll();
                }

                Assert.IsFalse(player.ControlLocked, "It never takes control from the player.");
                yield return null;
            }

            yield return ReleaseAll();
            Debug.Log($"[Recurring figure] {SceneManager.GetActiveScene().name} {(run ? "running" : "walking")}: in view at x {seenX:0.0}, fully there for {fadeAt - seenAt:0.00} s, fades from x {fadeX:0.0} for {goneAt - fadeAt:0.00} s, gone at x {goneX:0.0}.");
            Assert.Greater(seenAt, 0f, "The player gets to see it.");
            Assert.Greater(fadeAt - seenAt, 0.7f, "Fully there long enough to be noticed.");
            Assert.Greater(goneAt - fadeAt, 1f, "A gradual fade, never one step.");
            Assert.Less(moved, 0.001f, "Completely still the whole time.");
            Assert.IsTrue(figure.Gone && !body.enabled, $"Gone for good. At {player.transform.position}");
            Assert.GreaterOrEqual(X, endX - 0.5f, "It never slows the route.");

            // Starting the room again does not bring it back.
            FacilityUI.Current.RestartCheckpoint();
            yield return WaitRealUntil(() => FacilityUI.Current.IsReturning, 2f);
            yield return WaitRealUntil(() => !FacilityUI.Current.IsReturning && !player.ControlLocked, 8f);
            yield return WaitReal(0.5f);
            Assert.IsTrue(figure.Gone && !body.enabled, "Still gone after a checkpoint restart.");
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

        // The Containment Wing left the build on 14 Dec 2026 (the Lockdown Annex follows the Displacement Gallery), so
        // Continue can no longer load it by name. The scene itself is unchanged; restore it to the build to run this again.
        [UnityTest, Timeout(90000), Ignore("L04_ContainmentWing is out of the build since 14 Dec 2026: Continue cannot load it by name.")]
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

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04_WalkingPastTheLitCell_IsRememberedForTheExterior()
        {
            NarrativeFlags.ClearAll();
            yield return Load(Level04);
            yield return WaitForTheLanding();
            ObservedFlag flag = FindNamed("Lit Cell (remembered)").GetComponent<ObservedFlag>();
            Assert.AreEqual(NarrativeFlags.SawOccupiedCell, flag.Flag);
            Assert.IsFalse(NarrativeFlags.Get(NarrativeFlags.SawOccupiedCell), "Nothing is remembered before passing.");
            TeleportToFeet(new Vector3(flag.transform.position.x - 8f, 0f, 0f));
            yield return WaitReal(0.5f);
            Assert.IsFalse(NarrativeFlags.Get(NarrativeFlags.SawOccupiedCell), "Still nothing, a few metres short of it.");
            yield return WalkTo(flag.transform.position.x + 1f);
            yield return WaitReal(0.2f);
            Assert.IsTrue(NarrativeFlags.Get(NarrativeFlags.SawOccupiedCell), "Walking past the lit cell is remembered.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04_TheLanding_WalksOn_GlancingAtTheStillWreck_WithItsFlickeringAmberLight()
        {
            yield return Load(Level04);
            HoleLanding landing = Object.FindAnyObjectByType<HoleLanding>(FindObjectsInactive.Include);
            GameObject wreck = FindNamed("Wrecked Drone (sparking)");
            LightFlicker amber = wreck.GetComponentInChildren<LightFlicker>();
            Assert.NotNull(amber, "A small amber light on the wreck.");
            Assert.IsNull(wreck.GetComponentInChildren<Swappable>(true), "The wreck can never be swapped with.");
            Assert.IsEmpty(wreck.GetComponentsInChildren<Collider>(true), "Nothing to target or bump into.");
            float glance = 0f;
            bool walked = false;
            yield return WaitRealUntil(() =>
            {
                glance = Mathf.Max(glance, landing.GlanceWeight);
                walked |= landing.Stage == "Walking On";
                return landing.Finished;
            }, 20f);
            Assert.IsTrue(landing.Played && landing.Rolled, "The landing and the roll.");
            Assert.IsTrue(walked, "Then a few steps on.");
            Assert.Greater(glance, 0.9f, "With a glance at the wreck on the way.");
            Assert.Greater(X, landing.LandAt.position.x + 1.5f, "Walking forward, past the landing spot.");
            Assert.IsTrue(player.enabled && !player.ControlLocked && !FacilityUI.Current.IsCutscene, "Then control is back.");
            int before = amber.Flickers;
            yield return WaitReal(4f);
            Assert.Greater(amber.Flickers, before, "The amber light flickers now and then.");
        }

        private static AccessDoor L04Door(string name) => FindNamed(name).GetComponent<AccessDoor>();

        private static AccessDoor L04Exit() => FindNamed("Room 2 Holding Cell").transform.Find("Generated_Openings/Exit Door").GetComponent<AccessDoor>();

        private static bool IsOpenOrOpening(AccessDoor door) => door.State == AccessDoor.DoorState.Open || door.State == AccessDoor.DoorState.Opening;

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04_ThePuzzle_PadOpensTheShutter_TheCrateHoldsIt_TheExitNeedsTheCameraOffAndThePadHeld()
        {
            yield return Load(Level04);
            yield return WaitForTheLanding();
            ControlPanel pad = FindNamed("Pressure Pad (shutter and exit)").GetComponent<ControlPanel>();
            Swappable crate = FindNamed("Swap Crate (behind glass)").GetComponent<Swappable>();
            AccessDoor shutter = L04Door("Service Shutter");
            AccessDoor exit = L04Exit();
            ControlPanel panel = FindNamed("Camera Control Panel").GetComponent<ControlPanel>();
            SecurityCamera cam = FindNamed("Security Camera (walkway)").GetComponent<SecurityCamera>();
            Color grey = crate.GetComponentInChildren<Renderer>().sharedMaterial.GetColor("_BaseColor");
            Assert.IsTrue(Mathf.Max(grey.r, grey.g, grey.b) - Mathf.Min(grey.r, grey.g, grey.b) < 0.08f, $"A neutral grey crate, never orange. {grey}");

            // Into the room: the shutter and the exit are shut.
            TeleportToFeet(new Vector3(pad.transform.position.x - 2f, 0f, 0f));
            yield return WaitReal(1f);
            Assert.IsFalse(IsOpenOrOpening(shutter) || IsOpenOrOpening(exit), "Both shut on arrival.");

            // Standing on the pad opens the shutter; the exit stays shut while the camera is on (camera on, pad held).
            TeleportToFeet(new Vector3(pad.transform.position.x, 0f, 0f));
            yield return WaitRealUntil(() => shutter.State == AccessDoor.DoorState.Open, 5f);
            Assert.AreEqual(AccessDoor.DoorState.Open, shutter.State, "Standing on the pad opens the service shutter.");
            Assert.IsFalse(IsOpenOrOpening(exit), "Camera on, pad held: the exit stays locked.");

            // Stepping off closes it again (camera on, pad empty).
            TeleportToFeet(new Vector3(pad.transform.position.x - 2f, 0f, 0f));
            yield return WaitRealUntil(() => shutter.State == AccessDoor.DoorState.Closed, 5f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, shutter.State, "Leaving the pad closes the shutter.");
            Assert.IsFalse(IsOpenOrOpening(exit), "Camera on, pad empty: locked.");

            // On the pad, the swap with the crate behind the glass: the player lands on the raised platform, the crate on the pad.
            TeleportToFeet(new Vector3(pad.transform.position.x, 0f, 0f));
            yield return WaitReal(1f);
            Vector3 padAt = pad.transform.position;
            Bounds platform = FindNamed("Raised Platform (behind the glass)").GetComponent<Renderer>().bounds;
            yield return SwapAimedAt(crate);
            Assert.AreEqual(SwapRejection.None, ability.LastResult, "The crate beyond the glass is in sight and in reach.");
            yield return WaitReal(1f);
            Assert.AreEqual(platform.max.y, Feet.y, 0.15f, $"The player stands on the raised platform. Feet {Feet}");
            Assert.That(X, Is.InRange(platform.min.x, platform.max.x), "On top of it.");
            Assert.IsTrue(player.IsGrounded, "Landed naturally.");
            Assert.AreEqual(padAt.x, crate.Center.x, 0.6f, $"The crate took the player's place on the pad. Crate {crate.Center}");
            Assert.Less(crate.Center.y, 1.2f, "On the floor, not floating.");
            yield return WaitReal(1.5f);
            Assert.IsTrue(pad.IsOn, "The crate holds the pad down.");
            Assert.AreEqual(AccessDoor.DoorState.Open, shutter.State, "The shutter stays open.");
            Assert.IsFalse(IsOpenOrOpening(exit), "Still locked while the camera is on.");

            // From the platform the player can walk on, under the soffits and through the open shutter.
            yield return WalkTo(shutter.transform.position.x + 1.5f);
            Assert.Greater(X, shutter.transform.position.x + 1f, $"Walked from the platform through the shutter. At {player.transform.position}");

            // The panel past the shutter switches the camera off (camera off, pad held): the exit opens.
            TeleportToFeet(new Vector3(panel.transform.position.x - 0.8f, 0f, 0f));
            yield return WaitReal(0.6f);
            Assert.AreEqual("[E]  CAMERA OFF", panel.PromptText, "The panel offers to switch the camera off.");
            yield return Tap(keyboard.eKey);
            yield return WaitReal(0.3f);
            Assert.IsFalse(cam.IsActive, "E switches the camera off.");
            Assert.NotNull(panel.LastPressClip, "The panel is heard.");
            yield return WaitRealUntil(() => exit.State == AccessDoor.DoorState.Open, 6f);
            Assert.AreEqual(AccessDoor.DoorState.Open, exit.State, "Camera off and pad held: the exit opens.");

            // Taking the crate off the pad (camera off, pad empty) locks it again; putting it back opens it.
            Rigidbody crateBody = crate.GetComponent<Rigidbody>();
            crate.transform.position = padAt + new Vector3(-2.5f, 0.6f, 0f);
            if (crateBody != null)
            {
                crateBody.position = crate.transform.position;
            }

            yield return WaitRealUntil(() => !IsOpenOrOpening(exit), 6f);
            Assert.IsFalse(IsOpenOrOpening(exit), "Camera off, pad empty: the exit closes and locks.");
            crate.transform.position = padAt + new Vector3(0f, 0.6f, 0f);
            if (crateBody != null)
            {
                crateBody.position = crate.transform.position;
            }

            yield return WaitRealUntil(() => IsOpenOrOpening(exit), 6f);
            Assert.IsTrue(IsOpenOrOpening(exit), "With the crate back on the pad it opens again.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level04_TheCamera_SweepsTheWalkway_TheSoffitsHide_BeingSeenShutsTheShutter_ATimedCrossingIsUnseen()
        {
            yield return Load(Level04);
            yield return WaitForTheLanding();
            SecurityCamera cam = FindNamed("Security Camera (walkway)").GetComponent<SecurityCamera>();
            AccessDoor shutter = L04Door("Service Shutter");
            Bounds soffit1 = FindNamed("Cover Soffit 1").GetComponent<Renderer>().bounds;
            Bounds soffit2 = FindNamed("Cover Soffit 2").GetComponent<Renderer>().bounds;
            float behind1 = soffit1.center.x, behind2 = soffit2.center.x, between = (soffit1.max.x + soffit2.min.x) * 0.5f;
            TeleportToFeet(new Vector3(behind1, 0f, 0f));
            yield return WaitReal(1f);

            // Over a full sweep: under each soffit is never seen; the stretch between them is, part of the time.
            int frames = 0, seenBehind = 0, seenBetween = 0;
            float until = Time.realtimeSinceStartup + 2f * (2.5f + 1f) + 0.5f;
            while (Time.realtimeSinceStartup < until)
            {
                frames++;
                seenBehind += cam.CanSee(new Vector3(behind1, 1f, 0f)) || cam.CanSee(new Vector3(behind2, 1f, 0f)) ? 1 : 0;
                seenBetween += cam.CanSee(new Vector3(between, 1f, 0f)) ? 1 : 0;
                yield return null;
            }

            Assert.AreEqual(0, seenBehind, "Under the soffits the player is in cover.");
            Assert.That(seenBetween / (float)frames, Is.InRange(0.15f, 0.85f), $"The open stretch is watched part of the time, so there is a moment to cross. Seen {seenBetween}/{frames}");
            Assert.IsFalse(cam.IsAlarmed, "Waiting in cover is never seen.");

            // Being seen: the lockdown shuts the service shutter, and it lifts once out of view.
            TeleportToFeet(new Vector3(between, 0f, 0f));
            yield return WaitRealUntil(() => cam.IsAlarmed, 8f);
            Assert.IsTrue(cam.IsAlarmed, "Standing in the open, the camera sees the player.");
            Assert.IsTrue(shutter.IsLockedDown, "Detection puts the shutter into lockdown.");
            TeleportToFeet(new Vector3(behind1, 0f, 0f));
            yield return WaitRealUntil(() => !shutter.IsLockedDown && !cam.IsAlarmed, 6f);
            Assert.IsFalse(shutter.IsLockedDown, "Out of view, the lockdown lifts.");

            // A crossing timed to the sweep: wait under the first soffit until the cone rests at one end, then run across.
            yield return WaitRealUntil(() => Mathf.Abs(cam.SweepOffset) < 30f, 6f);
            yield return WaitRealUntil(() => Mathf.Abs(cam.SweepOffset) > 44f, 6f);
            yield return HoldRun();
            yield return WaitRealUntil(() => X > behind2, 4f);
            yield return ReleaseAll();
            Assert.Greater(X, behind2, $"Across to the second soffit. At {player.transform.position}");
            yield return WaitReal(1f);
            Assert.IsFalse(cam.IsAlarmed, "Timed right, the crossing goes unseen.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level04_TheEnding_TheFacilityBeyond_FiguresFadeAsThePlayerNears_TheSceneEndsAtTheDoorway()
        {
            yield return Load(Level04);
            yield return WaitForTheLanding();
            AccessDoor exit = L04Exit();
            LevelExit levelExit = Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include);
            Assert.AreEqual("L05_ContainmentBreach", levelExit.NextScene, "On to Level 5.");
            Assert.That(levelExit.transform.position.x, Is.InRange(exit.transform.position.x, exit.transform.position.x + 4f), "The scene ends just through the doorway.");
            ObservedFigure[] figures = FindNamed("Figures (the Observation Section)").GetComponentsInChildren<ObservedFigure>(true);
            Assert.AreEqual(3, figures.Length, "Three figures in the facility beyond.");
            TeleportToFeet(new Vector3(exit.transform.position.x - 3f, 0f, 0f));
            yield return WaitReal(2f);
            Assert.Greater(FindNamed("CM Follow Camera").GetComponent<CameraWallRunFraming>().ZoneDistance, 4f, "Near the exit the view widens onto the facility beyond.");
            foreach (ObservedFigure figure in figures)
            {
                Assert.IsTrue(figure.gameObject.activeInHierarchy, $"'{figure.name}' is there to be seen.");
            }

            yield return WaitReal(6f);
            foreach (ObservedFigure figure in figures)
            {
                Assert.Less(figure.Presence, 1f, $"'{figure.name}' fades as the player nears.");
            }
        }

        //==================== LEVEL 6 =====================
        // The Core Eye's watch on a standing player: chest or head in view.
        private static bool EyeSees(SecurityCamera eye, Vector3 at)
        {
            return eye.CanSee(at) || eye.CanSee(at + Vector3.up * 0.8f);
        }

        // Waits for the Core Eye's cone to pass over a place and leave it, so a swap there starts a safe window. A place it
        // never sweeps over is safe at once (after one full sweep without seeing it).
        private static IEnumerator WaitForTheEyeToPass(SecurityCamera eye, Vector3 at)
        {
            float started = Time.realtimeSinceStartup;
            while (!EyeSees(eye, at) && Time.realtimeSinceStartup - started < 13f)
            {
                yield return null;
            }

            yield return WaitRealUntil(() => !EyeSees(eye, at), 8f);
        }

        private static List<T> SortedByX<T>() where T : Component
        {
            var list = new List<T>(Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            list.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            return list;
        }

        // Places in the Central Core, measured in the scene (the hall is Room 3, its floor at y 12).
        private static readonly Vector3 CoreStandA = new Vector3(84.2f, 12.95f, 0f);      // Under housing A, beside the chamber: the Eye never sees it.
        private static readonly Vector3 CoreStandB = new Vector3(92.8f, 18.97f, 0f);      // Ring Walk 1's right edge, under housing B.
        private static readonly Vector3 CoreStandC = new Vector3(105.8f, 25.27f, 0f);     // Ring Walk 2's right edge, beside housing C.
        private static readonly Vector3 CoreHideLow = new Vector3(90.5f, 16.27f, 0f);     // On the machine base, under Ring Walk 1: never seen.
        private static readonly Vector3 CoreHideHigh = new Vector3(106f, 16.27f, 0f);     // On the machine base, under Ring Walk 2: never seen.
        private static readonly Vector3 CoreInTheOpen = new Vector3(82f, 13.1f, 0f);      // The hall floor before the chamber: the sweep finds it.

        private static bool IsMarkingShader(Renderer renderer)
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material != null && material.shader != null && material.shader.name == "TheSpaceBetween/Silhouette Marking")
                {
                    return true;
                }
            }

            return false;
        }

        // The lowest point of something that fell (its meshes only, not its particles or wires).
        private static float BottomOf(Transform fallen)
        {
            float bottom = float.MaxValue;
            foreach (MeshRenderer renderer in fallen.GetComponentsInChildren<MeshRenderer>())
            {
                bottom = Mathf.Min(bottom, renderer.bounds.min.y);
            }

            return bottom;
        }

        // The highest solid surface under something that fell, ignoring its own colliders.
        private static float FloorUnder(Transform fallen, out string floorName)
        {
            Vector3 from = new Vector3(fallen.position.x, BottomOf(fallen) + 0.6f, 0f);
            float best = float.MinValue;
            floorName = "nothing";
            foreach (float z in new[] { 0f, 2f, 4f, 5.2f, 6f })
            {
                from.z = z;
                foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.transform.IsChildOf(fallen) && hit.point.y > best && hit.point.y < from.y - 0.01f)
                    {
                        best = hit.point.y;
                        floorName = hit.collider.name;
                    }
                }
            }

            return best;
        }

        // Past the memory's zone, so the flashback is skipped and the puzzle is powered at once.
        private IEnumerator SkipTheCoreMemory(CoreFlashback memory)
        {
            Teleport(CoreHideLow);
            yield return WaitRealUntil(() => memory.Finished, 3f);
            Assert.IsTrue(memory.Finished && !memory.Played, $"Arriving past the chamber skips the memory. Stage {memory.Stage}");
        }

        [UnityTest]
        public IEnumerator Level06_TheMemoryAtTheChamberGlass_PlaysOnceWithinTwentySeconds_ThenThePresentIsRestored()
        {
            yield return Load(Level06);
            CoreFlashback memory = Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include);
            SecurityCamera eye = Object.FindAnyObjectByType<SecurityCamera>(FindObjectsInactive.Include);
            List<CradleShutter> shutters = SortedByX<CradleShutter>();
            SwapFeedback feedback = player.GetComponentInChildren<SwapFeedback>(true);
            Assert.NotNull(memory, "The Central Core has its memory.");
            Assert.IsFalse(memory.MemoryState.activeSelf, "The past is hidden before the memory.");
            Assert.IsFalse(eye.IsPowered, "The Core Eye sleeps until after the memory.");
            foreach (CradleShutter shutter in shutters)
            {
                Assert.IsFalse(shutter.IsPowered, $"'{shutter.name}' is not powered yet.");
            }

            Assert.AreEqual(0f, memory.MemoryWeight, 0.001f, "No memory grading before it plays.");
            Assert.LessOrEqual(memory.MaxSeconds, 20f, "The memory can never run past twenty seconds.");

            // Walking up to the chamber glass starts it.
            Teleport(CoreStandA);
            yield return WaitRealUntil(() => memory.IsPlaying, 3f);
            Assert.IsTrue(memory.IsPlaying, $"At the chamber, the memory begins. Stage {memory.Stage}");
            Assert.IsTrue(FacilityUI.Current.IsCutscene, "Control is taken for the memory.");

            yield return WaitRealUntil(() => memory.InMemory && memory.MemoryWeight > 0.95f, 6f);
            Assert.IsTrue(memory.InMemory, $"The present gives way to the past. Stage {memory.Stage}");
            Assert.IsTrue(memory.MemoryState.activeInHierarchy, "The past state is shown.");
            Assert.Greater(memory.MemoryWeight, 0.95f, "The memory grading is fully on.");
            Assert.NotNull(memory.Figure, "A figure stands in the chamber.");
            bool marked = false;
            foreach (Renderer renderer in memory.Figure.GetComponentsInChildren<Renderer>(true))
            {
                marked |= IsMarkingShader(renderer);
            }

            Assert.IsTrue(marked, "The figure is a silhouette that shows only the ochre marking.");
            yield return WaitRealUntil(() => memory.Figure.Weight > 0.9f, 3f);
            Assert.Greater(memory.Figure.Weight, 0.9f, "The figure's hand rises to the glass.");
            yield return WaitRealUntil(() => memory.PlayerReach != null && memory.PlayerReach.Weight > 0.9f, 4f);
            Assert.NotNull(memory.PlayerReach, "The protagonist reaches back.");
            Assert.Greater(memory.PlayerReach.Weight, 0.9f, "The protagonist's hand meets it.");

            yield return WaitRealUntil(() => memory.ExperimentSwapped, 8f);
            Assert.IsTrue(memory.ExperimentSwapped, $"The past experiment swaps its subject with the mass. Stage {memory.Stage}");

            yield return WaitRealUntil(() => memory.Finished, 15f);
            Assert.IsTrue(memory.Finished && memory.Played, $"The memory ends. Stage {memory.Stage}");
            Assert.IsFalse(memory.CutShort, "It ends by itself, not by the time limit.");
            Assert.LessOrEqual(memory.Elapsed, 20f, "From takeover to full control within twenty seconds.");
            Debug.Log($"[L06 memory] {memory.Elapsed:F2} s from takeover to control.");

            // The present, exactly as it was.
            Assert.IsFalse(memory.MemoryState.activeSelf, "The past is hidden again.");
            Assert.AreEqual(0f, memory.MemoryWeight, 0.001f, "The grading is gone.");
            Assert.IsFalse(FacilityUI.Current.IsCutscene, "The cutscene is over.");
            Assert.IsTrue(player.enabled && !player.ControlLocked, "Control is back.");
            if (feedback != null)
            {
                Assert.IsTrue(feedback.enabled, "The player's swap effect works again.");
            }

            Assert.IsTrue(eye.IsPowered, "The Core Eye wakes after the memory.");
            foreach (CradleShutter shutter in shutters)
            {
                Assert.IsTrue(shutter.IsPowered, $"'{shutter.name}' is powered after the memory.");
            }

            // Once per load: back at the glass, nothing plays again.
            Teleport(CoreStandA + Vector3.right * 0.6f);
            yield return WaitReal(1f);
            Assert.IsFalse(memory.IsPlaying, "The memory plays only once.");
            Assert.IsFalse(FacilityUI.Current.IsCutscene);
        }

        [UnityTest]
        public IEnumerator Level06_TheMemory_IsSkippedWhenThePlayerIsAlreadyPast_AndPutsThePresentBackIfCutShort()
        {
            yield return Load(Level06);
            CoreFlashback memory = Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include);
            SecurityCamera eye = Object.FindAnyObjectByType<SecurityCamera>(FindObjectsInactive.Include);
            yield return SkipTheCoreMemory(memory);
            Assert.IsTrue(eye.IsPowered, "Skipping the memory still wakes the Core Eye.");
            Assert.IsFalse(memory.MemoryState.activeSelf);
            Teleport(CoreStandA);
            yield return WaitReal(1f);
            Assert.IsFalse(memory.IsPlaying, "Back at the glass after skipping it, the memory does not play.");

            // A fresh load, the memory interrupted halfway (its object switched off): the present comes back at once.
            yield return Load(Level06);
            memory = Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include);
            eye = Object.FindAnyObjectByType<SecurityCamera>(FindObjectsInactive.Include);
            SwapFeedback feedback = player.GetComponentInChildren<SwapFeedback>(true);
            Teleport(CoreStandA);
            yield return WaitRealUntil(() => memory.InMemory, 8f);
            Assert.IsTrue(memory.InMemory, $"The memory is under way. Stage {memory.Stage}");
            memory.enabled = false;
            yield return null;
            Assert.IsFalse(memory.MemoryState.activeSelf, "Cut short, the past is hidden.");
            Assert.AreEqual(0f, memory.MemoryWeight, 0.001f, "Cut short, the grading is gone.");
            Assert.IsFalse(FacilityUI.Current.IsCutscene, "Cut short, the cutscene ends.");
            if (feedback != null)
            {
                Assert.IsTrue(feedback.enabled, "Cut short, the player's swap effect is back.");
            }

            Assert.IsTrue(eye.IsPowered, "Cut short, the puzzle is still powered.");
            yield return WaitRealUntil(() => player.enabled && !player.ControlLocked, 2f);
            Assert.IsTrue(player.enabled && !player.ControlLocked, "Cut short, control is back.");
        }

        [UnityTest]
        public IEnumerator Level06_ClimbingTheMachine_EachHousingOut_ShakesDropsTwoTanksAndRacesTheWheels_ThenTheWheelsFall_TheLightsGoOneByOne_AndTheExitOpens()
        {
            yield return Load(Level06);
            ShowAllRooms();
            CoreFlashback memory = Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include);
            CoreShutdown core = Object.FindAnyObjectByType<CoreShutdown>(FindObjectsInactive.Include);
            SecurityCamera eye = Object.FindAnyObjectByType<SecurityCamera>(FindObjectsInactive.Include);
            Assert.AreEqual(3, core.AnchorCount);
            AccessDoor door = ExitDoorOf(core);
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The way on is sealed while the core runs.");
            List<CoreAnchor> anchors = SortedByX<CoreAnchor>();
            List<CradleShutter> shutters = SortedByX<CradleShutter>();
            Assert.AreEqual(3, shutters.Count, "A shutter over every cradle.");
            yield return SkipTheCoreMemory(memory);
            ShowAllRooms();

            Vector3[] standAt = { CoreStandA, CoreStandB, CoreStandC };
            Vector3[] hideAt = { CoreHideLow, CoreHideLow, CoreHideHigh };
            float lastWheels = core.WheelDrive;
            Assert.AreEqual(1f, core.MachineDrive, 0.01f, "The machine runs at full speed to begin with.");
            Assert.AreEqual(1f, lastWheels, 0.01f, "The wheels turn at their own speed to begin with.");
            Color amber = anchors[0].ShownColor;
            Assert.Greater(amber.r, amber.g, "The cradles' lights start amber.");
            foreach (CoreAnchor anchor in anchors)
            {
                Assert.NotNull(anchor.Wire, $"'{anchor.name}' has its wire to the core.");
                Assert.AreEqual(2, anchor.Drops.Count, $"'{anchor.name}' holds two containment tanks.");
            }

            // The rods' pulses are heard: a quiet fizz with each pulse.
            TankExperiment anyTank = anchors[0].Drops[0];
            int heardBefore = anyTank.PulsesHeard;
            yield return WaitRealUntil(() => anyTank.PulsesHeard > heardBefore, 6f);
            Assert.Greater(anyTank.PulsesHeard, heardBefore, "Each pulse down a rod is heard.");
            var hung = new Dictionary<TankExperiment, Vector3>();
            foreach (CoreAnchor anchor in anchors)
            {
                foreach (TankExperiment tank in anchor.Drops)
                {
                    hung[tank] = tank.Tank.position;
                }
            }
            for (int i = 0; i < 3; i++)
            {
                Teleport(hideAt[i]);
                yield return WaitForTheEyeToPass(eye, standAt[i]);
                yield return WaitRealUntil(() => !eye.IsAlarmed && shutters[i].IsOpen, 5f);
                Assert.IsFalse(eye.IsAlarmed, $"Waiting under cover {i + 1}, the player is not seen.");
                Teleport(standAt[i]);
                yield return WaitReal(0.4f);
                Assert.IsTrue(shutters[i].IsOpen, $"Shutter {i + 1} is open while the Eye looks elsewhere.");
                yield return SwapWith(anchors[i].Anchor);
                Assert.AreEqual(SwapRejection.None, ability.LastResult, $"Housing {i + 1} can be swapped from where it is reached. At {player.transform.position}");
                yield return WaitReal(0.2f);
                Assert.IsTrue(anchors[i].Released, $"Swapping housing {i + 1} out of its cradle displaces it. Anchor at {anchors[i].Anchor.Center}");
                Assert.AreEqual(i + 1, core.StepsShown, $"Housing {i + 1} is felt at once.");
                Color pad = anchors[i].ShownColor;
                Assert.IsTrue(pad.g > pad.r && pad.g > pad.b, $"Cradle {i + 1}'s light (and its wire) turns green. {pad}");
                foreach (TankExperiment tank in anchors[i].Drops)
                {
                    Assert.IsTrue(tank.IsBroken, $"Housing {i + 1}: the rod of '{tank.name}' at x {tank.transform.position.x:F1} snaps.");
                }

                if (i < 2)
                {
                    yield return WaitRealUntil(() => System.Linq.Enumerable.All(anchors[i].Drops, t => t.GlassBroken), 5f);
                    foreach (TankExperiment tank in anchors[i].Drops)
                    {
                        Vector3 from = hung[tank];
                        Assert.IsTrue(tank.GlassBroken, $"'{tank.name}' lands and its glass breaks.");
                        Assert.Less(tank.Tank.position.y, from.y - 5f, $"'{tank.name}' fell from {from} to {tank.Tank.position}.");
                        Assert.AreEqual(from.x, tank.Tank.position.x, 0.6f, "It falls straight down.");
                        float floor = FloorUnder(tank.Tank, out string floorName);
                        Assert.AreEqual(floor, BottomOf(tank.Tank), 0.08f, $"'{tank.name}' rests on '{floorName}', not in it or above it.");
                    }

                    Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The way on stays sealed until the last housing.");
                    Assert.IsFalse(core.LightsOut, $"The core's lights stay on after housing {i + 1}.");
                    Assert.IsTrue(anchors.TrueForAll(a => a.IsLit), $"Every housing stays lit after housing {i + 1}.");
                    Assert.Greater(core.WheelDrive, lastWheels + 0.8f, $"The wheels race faster after housing {i + 1}: {core.WheelDrive:F2} times.");
                    Assert.AreEqual(1f, core.MachineDrive, 0.01f, "The rest of the machine keeps going.");
                    lastWheels = core.WheelDrive;
                }
            }

            CharacterFacing facing = player.GetComponentInChildren<CharacterFacing>();
            yield return WaitRealUntil(() => core.Stage != "Running" && !core.Stage.StartsWith("Step"), 2f);
            Assert.IsTrue(FacilityUI.Current.IsCutscene && GameplayHold.Active, "Control is held while the core goes down.");
            Assert.IsFalse(eye.IsPowered, "The Core Eye goes dark with it.");
            yield return WaitRealUntil(() => core.WheelsDown && core.LandedCount == core.FallenCount, 8f);
            Assert.IsTrue(core.WheelsDown, "Both wheels break off.");
            Assert.AreEqual(8, core.FallenCount, "Six tanks and two wheels have fallen.");
            Assert.AreEqual(core.FallenCount, core.LandedCount, "Everything that fell has landed.");

            // One light at a time, never all at once.
            var goneAt = new List<float>();
            int seen = core.LightsGone;
            yield return WaitRealUntil(() =>
            {
                if (core.LightsGone > seen)
                {
                    seen = core.LightsGone;
                    goneAt.Add(Time.realtimeSinceStartup);
                }

                return core.LightsOut;
            }, 12f);
            Assert.IsTrue(core.LightsOut, "After the last housing the lights go out.");
            Assert.GreaterOrEqual(goneAt.Count, 8, $"The lights go one by one: {goneAt.Count} steps.");
            Assert.Greater(goneAt[goneAt.Count - 1] - goneAt[0], 2f, "Spread over seconds, not all at once.");
            Assert.IsTrue(anchors.TrueForAll(a => !a.IsLit), "The housings' lights are out too.");
            yield return WaitRealUntil(() => core.Stage == "Emergency", 10f);
            yield return WaitReal(0.5f);
            Assert.AreEqual("Emergency", core.Stage, "The shutdown ends on the emergency lights.");
            Assert.IsTrue(facing.IsHeld && facing.TargetSign > 0f, "The protagonist is turned toward the exit, and held there.");
            Assert.AreEqual(90f, Mathf.DeltaAngle(0f, facing.transform.localEulerAngles.y), 5f, "The model faces along +X, toward the exit.");
            yield return WaitRealUntil(() => core.IsDown, 12f);
            Assert.IsTrue(core.IsDown, $"The shutdown finishes. Stage {core.Stage}");
            Assert.AreEqual(0f, core.MachineDrive, 0.01f, "The machine has stopped.");
            TankExperiment[] tanks = Object.FindObjectsByType<TankExperiment>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int displaced = 0;
            foreach (TankExperiment tank in tanks)
            {
                displaced += tank.Displacements;
            }
            Assert.IsFalse(facing.IsHeld, "With control back, facing follows the player again.");
            yield return WaitRealUntil(() => door.State == AccessDoor.DoorState.Open, 4f);
            Assert.AreEqual(AccessDoor.DoorState.Open, door.State, "The sealed exit opens.");
            Assert.IsFalse(GameplayHold.Active, "Control comes back.");
            Assert.IsFalse(FacilityUI.Current.IsCutscene);
            yield return WaitReal(5.2f);
            foreach (TankExperiment tank in tanks)
            {
                displaced -= tank.Displacements;
                Assert.Less(tank.PulsePosition, 0f, "No pulse runs down a dead rod.");
            }

            Assert.AreEqual(0, displaced, "The experiments stop with the machine.");

            // Through the door and up the spiral stair in the emergency-lit shaft: holding right climbs all of it, round
            // behind the column, and the top landing is the way out. The Ascent follows, with no loading line.
            LevelExit exit = Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include);
            Assert.AreEqual(Level07, exit.NextScene);
            Assert.AreEqual("", exit.LoadingMessage, "No words between the core and the Ascent.");
            SpiralStair stair = Object.FindAnyObjectByType<SpiralStair>();
            Assert.IsNotNull(stair, "A spiral stair climbs out of the core.");
            Assert.Greater(exit.GetComponent<BoxCollider>().bounds.min.y, stair.TopHeight - 0.1f, "The way out is at the top of the stair.");
            Teleport(new Vector3(door.transform.position.x - 3f, 12.97f, 0f));
            yield return WaitReal(0.3f);
            Press(keyboard.dKey);
            float furthestBack = 0f;
            PlayerSounds sounds = player.GetComponentInChildren<PlayerSounds>();
            StairClimbOut climbOut = Object.FindAnyObjectByType<StairClimbOut>(FindObjectsInactive.Include);
            Assert.IsNotNull(climbOut, "The end of the stair is a cutscene.");
            bool metalStep = false;
            float takenAtTurns = -1f;
            bool cutsceneBeforeExit = false;
            Transform view = Camera.main.transform;
            Vector3 cameraAtTakeover = Vector3.zero;
            float feetAtTakeover = 0f;
            float takenAt = -1f;
            float cameraDrift = 0f;
            yield return WaitRealUntil(() =>
            {
                furthestBack = Mathf.Max(furthestBack, player.transform.position.z);
                metalStep |= stair.Steering && sounds.LastClip != null && sounds.LastSurface != null && sounds.LastClip.name.StartsWith("FS_Metal");
                if (takenAtTurns < 0f && climbOut.Played)
                {
                    takenAtTurns = stair.TurnsClimbed;
                    takenAt = Time.realtimeSinceStartup;
                    cameraAtTakeover = view.position;
                    feetAtTakeover = player.transform.position.y;
                }

                if (takenAt >= 0f)
                {
                    cameraDrift = Mathf.Max(cameraDrift, Vector3.Distance(view.position, cameraAtTakeover));
                }

                cutsceneBeforeExit |= climbOut.Played && !exit.Used && FacilityUI.Current.IsCutscene && !player.enabled;
                return exit.Used;
            }, 20f);
            yield return ReleaseAll();
            Assert.IsTrue(exit.Used, $"Holding right climbs the stair to the way out. At {player.transform.position}, {stair.TurnsClimbed:F2} turns up");
            Assert.Greater(furthestBack, 2.5f, "The climb goes round behind the column.");
            Assert.IsTrue(metalStep, "The steel treads ring under the feet (the stair's metal steps).");
            Assert.Greater(player.transform.position.y, stair.TopHeight, "The way out is reached at the top.");

            // Near the top the cutscene takes over: the camera stays where it is while the protagonist walks on up the
            // stair, and the way out at the top hands over to the Ascent with them still walking.
            Assert.IsTrue(cutsceneBeforeExit, "Control is taken (a cutscene) before the way out.");
            Assert.AreEqual(climbOut.StartAtTurns, takenAtTurns, 0.2f, "It takes over near the end of the stair.");
            Assert.IsTrue(climbOut.Finished, $"The cutscene has handed over to the way out. Stage {climbOut.Stage}");
            Assert.IsTrue(climbOut.HoldCamera != null && climbOut.HoldCamera.enabled, "The still camera has taken over.");
            Assert.Greater(player.transform.position.y - feetAtTakeover, 1.5f, $"They walk on up the stair. Risen {player.transform.position.y - feetAtTakeover:F2} m");
            Assert.Less(cameraDrift, 0.6f, $"The camera stays where it was. It moved {cameraDrift:F2} m while they climbed {player.transform.position.y - feetAtTakeover:F2} m");
            float xAtExit = player.transform.position.x;
            yield return WaitReal(0.4f);
            Assert.Greater(player.transform.position.x, xAtExit + 0.3f, "They keep walking as the Ascent loads.");
            yield return WaitRealUntil(() => FacilityUI.Current.LoadingVisible, 2f);
            Assert.IsTrue(FacilityUI.Current.LoadingVisible, "The loading screen comes up.");
            Assert.AreEqual("", FacilityUI.Current.LoadingMessage, "The loading screen is blank.");
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == Level07, 15f);
            Assert.AreEqual(Level07, SceneManager.GetActiveScene().name, "The Ascent loads.");

            // The Ascent opens on a walk in (the Falling Bridge, 8 Dec): from the top landing of the same stair, out
            // through the tower door onto the bridge. The door locks behind, and control comes back on the bridge.
            WalkIn walkIn = null;
            yield return WaitRealUntil(() => (walkIn = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include)) != null, 5f);
            Assert.IsNotNull(walkIn, "The Ascent opens on a walk in.");
            yield return null;
            Gather();
            SpiralStair arrival = Object.FindAnyObjectByType<SpiralStair>();
            Assert.IsNotNull(arrival, "The Ascent starts at the top of a spiral stair.");
            yield return WaitRealUntil(() => walkIn.Stage == "Walking In" || walkIn.Finished, 10f);
            Assert.IsTrue(walkIn.Played && GameplayHold.Active, $"Held while they walk in. Stage {walkIn.Stage}");
            Assert.AreEqual(arrival.TopHeight, player.GetComponent<CharacterController>().bounds.min.y, 0.3f, "The walk starts on the stair's top landing.");
            Assert.Less(X, walkIn.StopAt.position.x - 5f, $"Still on the way in. At {player.transform.position}");
            yield return WaitForTheWalkIn();
            Assert.AreEqual(walkIn.StopAt.position.x, X, 0.1f, "They stop on the bridge, where control comes back.");
            Assert.IsFalse(GameplayHold.Active || FacilityUI.Current.IsCutscene, "Control is back.");
            AccessDoor towerDoor = FindNamed("Tower Door").GetComponent<AccessDoor>();
            Assert.AreEqual(AccessDoor.DoorState.Closed, towerDoor.State, "The tower door has shut behind them.");
            Assert.IsTrue(towerDoor.IsLocked, "And stays locked.");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Level06_TheTankFigures_AreDisplacedEveryThreeToFiveSeconds_EachInItsOwnTime_WithAPulseDownTheRod()
        {
            yield return Load(Level06);
            TankExperiment[] tanks = Object.FindObjectsByType<TankExperiment>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Assert.AreEqual(6, tanks.Length, "Six tanks, six experiments.");
            var times = new List<float>[tanks.Length];
            var counts = new int[tanks.Length];
            var pulse = new float[tanks.Length];
            var all = new List<float>();
            for (int i = 0; i < tanks.Length; i++)
            {
                times[i] = new List<float>();
                counts[i] = tanks[i].Displacements;
                Assert.AreEqual(0, tanks[i].GetComponentsInChildren<Swappable>(true).Length, "Decoration: never a swap target.");
            }

            float until = Time.time + 17f;
            while (Time.time < until)
            {
                for (int i = 0; i < tanks.Length; i++)
                {
                    if (tanks[i].Displacements != counts[i])
                    {
                        counts[i] = tanks[i].Displacements;
                        times[i].Add(Time.time);
                        all.Add(Time.time);
                        Assert.IsTrue(tanks[i].IsSplit, "The figure splits with the player's own swap effect.");
                        Assert.Greater(pulse[i], 0.9f, "As the pulse reaches the tank.");
                    }

                    pulse[i] = tanks[i].PulsePosition;
                }

                yield return null;
            }

            float shortest = 99f, longest = 0f;
            foreach (List<float> each in times)
            {
                Assert.GreaterOrEqual(each.Count, 3, "Each tank goes off again and again.");
                for (int i = 1; i < each.Count; i++)
                {
                    shortest = Mathf.Min(shortest, each[i] - each[i - 1]);
                    longest = Mathf.Max(longest, each[i] - each[i - 1]);
                }
            }

            int together = 0;
            foreach (float at in all)
            {
                together = Mathf.Max(together, all.FindAll(other => Mathf.Abs(other - at) < 0.1f).Count);
            }

            Debug.Log($"[Measure] L06 tanks: {all.Count} displacements in 17 s, {shortest:F2} to {longest:F2} s apart in one tank, at most {together} at once");
            Assert.GreaterOrEqual(shortest, 2.95f);
            Assert.LessOrEqual(longest, 5.1f);
            Assert.Less(together, 4, "Never all together.");
        }

        [UnityTest]
        public IEnumerator Level06_SpiralStair_HoldingRightClimbsFromTheFootToTheWayOut()
        {
            yield return Load(Level06);
            yield return SkipTheCoreMemory(Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include));
            SpiralStair stair = Object.FindAnyObjectByType<SpiralStair>();
            LevelExit exit = Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include);
            float foot = stair.transform.position.y;

            // Just before the foot, holding right climbs all four turns to the way out, placed by the collider so this
            // holds wherever the collider sits on the player's pivot.
            PlaceFeet(new Vector3(stair.transform.position.x - 1.5f, foot, 0f));
            yield return WaitReal(0.5f);
            float furthestBack = 0f;
            float highest = Feet.y;
            Press(keyboard.dKey);
            yield return WaitRealUntil(() =>
            {
                furthestBack = Mathf.Max(furthestBack, Feet.z);
                highest = Mathf.Max(highest, Feet.y);
                return exit.Used || highest > stair.TopHeight - 0.2f;
            }, 20f);
            yield return ReleaseAll();
            Assert.Greater(furthestBack, 2.5f, $"The climb goes round behind the column. Feet at {Feet}, {stair.TurnsClimbed:F2} turns up");
            Assert.Greater(highest, stair.TopHeight - 0.2f, $"Holding right climbs to the top. Highest {highest:F2} of {stair.TopHeight:F2}, {stair.TurnsClimbed:F2} turns up");
        }

        [UnityTest]
        public IEnumerator Level06_TheCoreEye_SweepsTheHall_BeingSeenShuttersTheHousings_AndTheDronesCome()
        {
            yield return Load(Level06);
            ShowAllRooms();
            CoreFlashback memory = Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include);
            SecurityCamera eye = Object.FindAnyObjectByType<SecurityCamera>(FindObjectsInactive.Include);
            List<CoreAnchor> anchors = SortedByX<CoreAnchor>();
            List<CradleShutter> shutters = SortedByX<CradleShutter>();
            yield return SkipTheCoreMemory(memory);

            // On the machine base under Ring Walk 1, a whole sweep passes without the Eye finding the player.
            bool alarmed = false;
            float least = 0f, most = 0f;
            float started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 12.5f)
            {
                alarmed |= eye.IsAlarmed;
                least = Mathf.Min(least, eye.SweepOffset);
                most = Mathf.Max(most, eye.SweepOffset);
                yield return null;
            }

            Assert.Greater(most - least, 80f, "The Eye sweeps the hall from side to side.");
            Assert.IsFalse(alarmed, "Under the ring walk the sweep never finds the player.");
            foreach (CradleShutter shutter in shutters)
            {
                Assert.IsTrue(shutter.IsOpen, $"'{shutter.name}' stays open.");
            }

            // Out in the open, the sweep finds the player and every cradle shutters.
            Teleport(CoreInTheOpen);
            yield return WaitRealUntil(() => eye.IsAlarmed, 13f);
            Assert.IsTrue(eye.IsAlarmed, "In the open, the sweep finds the player.");
            yield return WaitReal(0.5f);
            foreach (CradleShutter shutter in shutters)
            {
                Assert.IsTrue(shutter.IsShut, $"'{shutter.name}' drops shut.");
            }

            Assert.IsFalse(anchors[0].Anchor.CanSwap, "A shut cradle locks its housing, even from below.");
            Assert.IsFalse(anchors[0].Released);

            // The drones contain them, and the chamber starts again with its cradles open.
            yield return WaitUntilContained("The Core Eye");
            Assert.AreEqual(66.5f, X, 0.6f, "Back at the chamber's entrance.");
            Assert.IsFalse(eye.IsAlarmed, "The alarm ends.");
            yield return WaitRealUntil(() => shutters.TrueForAll(s => s.IsOpen), 3f);
            foreach (CradleShutter shutter in shutters)
            {
                Assert.IsTrue(shutter.IsOpen, $"'{shutter.name}' rises open again.");
                Assert.IsTrue(shutter.Anchor.Anchor.CanSwap, $"'{shutter.name}' unlocks its housing.");
            }
        }

        // Arriving from the Annex: the gate opens first, the protagonist walks through it on their own feet (the real
        // controller, so the footsteps are heard), the gate closes only once their back is clear of it, then control.
        [UnityTest, Timeout(90000)]
        public IEnumerator Level06_ArrivingFromTheAnnex_TheGateOpensFirst_TheyWalkThrough_ItClosesOnlyBehindThem_WithFootsteps()
        {
            yield return Load(Level06);
            WalkIn first = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            FacilityUI.Current.LoadScene(Level06, string.Empty, 0);
            WalkIn walkIn = null;
            yield return WaitRealUntil(() => (walkIn = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include)) != null && walkIn != first, 15f);
            Assert.IsTrue(walkIn != null && walkIn != first, "The Central Core loads again at its first room.");
            yield return null;
            Gather();
            AccessDoor door = walkIn.DoorBehind;
            Assert.NotNull(door, "The walk in has its gate.");
            PlayerSounds sounds = player.GetComponentInChildren<PlayerSounds>();
            CharacterController body = player.GetComponent<CharacterController>();
            Collider doorCollider = door.GetComponentInChildren<Collider>();
            yield return WaitRealUntil(() => walkIn.Played && FacilityUI.Current.IsCutscene, 10f);
            Assert.IsTrue(walkIn.Played && FacilityUI.Current.IsCutscene, $"Arriving at the start plays the walk in. Stage {walkIn.Stage}");
            yield return WaitRealUntil(() => walkIn.Stage == "Door Opening" || walkIn.Stage == "Walking In", 10f);
            Assert.AreEqual("Door Opening", walkIn.Stage, "Placed behind the loading screen, they wait for the gate to open.");
            Assert.AreNotEqual(AccessDoor.DoorState.Open, door.State, "The gate is still shut when the walk in begins.");

            float startX = X;
            bool movedBeforeOpen = false, sawOpen = false, closedEarly = false;
            float biggestJump = 0f, lastX = X, clearanceAtClose = float.NaN;
            int stepsBefore = sounds.StepsPlayed;
            AccessDoor.DoorState lastState = door.State;
            yield return WaitRealUntil(() =>
            {
                float x = X;
                biggestJump = Mathf.Max(biggestJump, Mathf.Abs(x - lastX));
                lastX = x;
                if (!sawOpen && Mathf.Abs(x - startX) > 0.2f)
                {
                    movedBeforeOpen = true;
                }

                if (door.State == AccessDoor.DoorState.Open)
                {
                    sawOpen = true;
                }

                if (sawOpen && lastState == AccessDoor.DoorState.Open && door.State == AccessDoor.DoorState.Closing)
                {
                    clearanceAtClose = body.bounds.min.x - doorCollider.bounds.max.x;
                    closedEarly = clearanceAtClose < 0f;
                }

                lastState = door.State;
                return walkIn.Finished;
            }, 25f);
            Assert.IsTrue(walkIn.Finished, $"The walk in ends. Stage {walkIn.Stage}");
            Debug.Log($"[L06 gate] start x {startX:F2}, clearance when it began to close {clearanceAtClose:F2} m, biggest frame step {biggestJump:F3} m, steps {sounds.StepsPlayed - stepsBefore}");
            Assert.IsTrue(sawOpen, "The gate opens.");
            Assert.IsFalse(movedBeforeOpen, "The protagonist waits for the gate to open before walking.");
            Assert.IsFalse(float.IsNaN(clearanceAtClose), "The gate closes behind them during the cutscene.");
            Assert.IsFalse(closedEarly, $"The gate starts closing only once they are fully through ({clearanceAtClose:F2} m clear).");
            Assert.Less(biggestJump, 0.5f, "No teleport: the walk is continuous.");
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The gate is shut when control comes back.");
            Assert.Greater(sounds.StepsPlayed - stepsBefore, 3, "Footsteps are heard during the walk in.");
            Assert.IsTrue(player.enabled && !player.ControlLocked && !FacilityUI.Current.IsCutscene, "Control is back.");

            // Standing still: silence. Walking: footsteps, at a walking rhythm (no doubles).
            yield return WaitReal(0.6f);
            int standing = sounds.StepsPlayed;
            yield return WaitReal(1.5f);
            Assert.AreEqual(standing, sounds.StepsPlayed, "No footsteps while standing still.");
            float from = X;
            Press(keyboard.dKey);
            yield return WaitReal(2f);
            yield return ReleaseAll();
            int walked = sounds.StepsPlayed - standing;
            float metres = Mathf.Abs(X - from);
            Debug.Log($"[L06 gate] after control: {walked} steps over {metres:F2} m");
            Assert.Greater(walked, 2, "Walking with control plays footsteps.");
            Assert.Less(walked / Mathf.Max(metres, 0.1f), 2.2f, "One step per footfall, never doubled.");
        }

        // Being seen by the Core Eye must never cost the swap: after CONTAINED and the restart, every housing can be swapped
        // out exactly as before, with the same rules (shutters, line of sight, range) as a run that was never seen.
        [UnityTest, Timeout(180000)]
        public IEnumerator Level06_AfterBeingDetected_AndContained_SwappingWorksAgain_WithTheSameRules()
        {
            yield return Load(Level06);
            ShowAllRooms();
            CoreFlashback memory = Object.FindAnyObjectByType<CoreFlashback>(FindObjectsInactive.Include);
            SecurityCamera eye = Object.FindAnyObjectByType<SecurityCamera>(FindObjectsInactive.Include);
            List<CoreAnchor> anchors = SortedByX<CoreAnchor>();
            List<CradleShutter> shutters = SortedByX<CradleShutter>();
            yield return SkipTheCoreMemory(memory);
            Assert.IsTrue(ability.enabled, "The swap works before anything is seen.");

            // Seen in the open, twice in a row, so a second detection straight after a restart is covered too.
            for (int round = 1; round <= 2; round++)
            {
                Teleport(CoreInTheOpen);
                yield return WaitRealUntil(() => eye.IsAlarmed, 13f);
                Assert.IsTrue(eye.IsAlarmed, $"Round {round}: in the open, the sweep finds the player.");
                yield return WaitReal(0.5f);
                Assert.IsFalse(anchors[0].Anchor.CanSwap, $"Round {round}: while the alarm runs, the shut cradles lock the housings.");
                yield return WaitUntilContained("The Core Eye");
                yield return WaitRealUntil(() => ability.enabled, 3f);
                Debug.Log($"[L06 swap after detection] round {round}: swap enabled {ability.enabled}, alarmed {eye.IsAlarmed}, shutters open {shutters.TrueForAll(sh => sh.IsOpen)}, cutscene {FacilityUI.Current.IsCutscene}, hold {GameplayHold.Active}");
                Assert.IsTrue(ability.enabled, $"Round {round}: with control back, the swap is back too.");
                Assert.IsFalse(GameplayHold.Active, $"Round {round}: nothing holds the player.");
            }

            // Where the first two cradles' tanks hang (on their swaying pivots), to see the restart put them back.
            var tankRest = new Dictionary<TankExperiment, (Transform parent, Vector3 local)>();
            for (int i = 0; i < 2; i++)
            {
                foreach (TankExperiment drop in anchors[i].Drops)
                {
                    tankRest[drop] = (drop.Tank.parent, drop.Tank.localPosition);
                }
            }

            // The same rules as ever: under cover until the Eye has passed, then each housing from where it is reached.
            Vector3[] standAt = { CoreStandA, CoreStandB, CoreStandC };
            Vector3[] hideAt = { CoreHideLow, CoreHideLow, CoreHideHigh };
            for (int i = 0; i < 2; i++)
            {
                Teleport(hideAt[i]);
                yield return WaitForTheEyeToPass(eye, standAt[i]);
                yield return WaitRealUntil(() => !eye.IsAlarmed && shutters[i].IsOpen, 5f);
                Teleport(standAt[i]);
                yield return WaitReal(0.4f);
                Assert.IsTrue(shutters[i].IsOpen && anchors[i].Anchor.CanSwap, $"Housing {i + 1} can be swapped once the Eye looks away.");
                yield return SwapWith(anchors[i].Anchor);
                Debug.Log($"[L06 swap after detection] housing {i + 1}: {ability.LastResult}, released {anchors[i].Released}, target status {ability.TargetStatus}");
                Assert.AreEqual(SwapRejection.None, ability.LastResult, $"After being contained, housing {i + 1} swaps. At {player.transform.position}");
                yield return WaitReal(0.2f);
                Assert.IsTrue(anchors[i].Released, $"Housing {i + 1} leaves its cradle.");
            }

            // The rules are not loosened: a shut cradle still refuses.
            Teleport(CoreInTheOpen);
            yield return WaitRealUntil(() => eye.IsAlarmed, 13f);
            yield return WaitReal(0.5f);
            Assert.IsFalse(anchors[2].Anchor.CanSwap, "A shut cradle still locks its housing.");

            // Being caught restarts the chamber: the two housings, their lights and wires and the four fallen tanks go back.
            yield return WaitUntilContained("The Core Eye");
            yield return WaitReal(0.3f);
            var wireBlock = new MaterialPropertyBlock();
            for (int i = 0; i < 2; i++)
            {
                Assert.IsFalse(anchors[i].Released, $"After the restart, housing {i + 1} is back in its cradle.");
                Color pad = anchors[i].ShownColor;
                Assert.Greater(pad.r, pad.g, $"After the restart, cradle {i + 1}'s light is amber again: {pad}.");
                anchors[i].Wire.GetPropertyBlock(wireBlock);
                Color wire = wireBlock.GetColor("_BaseColor");
                Assert.Greater(wire.r, wire.g, $"After the restart, cradle {i + 1}'s wire is amber again: {wire}.");
                foreach (TankExperiment drop in anchors[i].Drops)
                {
                    Assert.IsFalse(drop.IsBroken || drop.GlassBroken, $"After the restart, {drop.name}'s tank is whole and hanging again.");
                    Assert.AreEqual(tankRest[drop].parent, drop.Tank.parent, $"After the restart, {drop.name}'s tank hangs from its pivot again.");
                    Assert.Less(Vector3.Distance(drop.Tank.localPosition, tankRest[drop].local), 0.01f, $"After the restart, {drop.name}'s tank is back where it hung.");
                }
            }
        }

        //==================== LEVEL 7: THE FALLING BRIDGE =====================
        private static BridgeCollapse TheCollapse() => Object.FindAnyObjectByType<BridgeCollapse>(FindObjectsInactive.Include);
        private const string L07Encounter = "Drone Encounter (two drones collide, the bridge breaks; once per level load)";
        private const string L07Flytrap = "Venus Flytrap (circles the bridge while it falls)";
        private const string L07EncounterTrigger = "Encounter Trigger (walking past the observation point, first metres of Span C1)";
        private const string L07Music = "L07 Music (Trailer and chase music, from the walk-in to the upper platform)";

        // The drone encounter plays once per level load. A test of the collapse itself starts as a retry after a fall does:
        // with the encounter used up, the Collapse Trigger starts the collapse.
        private static void SkipTheDroneEncounter()
        {
            FindNamed(L07EncounterTrigger).SetActive(false);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level07_FallingBridge_ArrivingAtTheStart_PlaysTheWalkIn_TheTowerDoorLocksBehind_AndTheRevealIsWide()
        {
            yield return Load(Level07);
            WalkIn first = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include);
            Assert.IsFalse(first.Played, $"Opened with the player on the stair, the walk in is skipped. Stage {first.Stage}");

            // As the L06 exit does: the level loaded at its first room.
            FacilityUI.Current.LoadScene(Level07, string.Empty, 0);
            WalkIn walkIn = null;
            yield return WaitRealUntil(() => (walkIn = Object.FindAnyObjectByType<WalkIn>(FindObjectsInactive.Include)) != null && walkIn != first, 15f);
            Assert.IsTrue(walkIn != null && walkIn != first, "The Ascent loads again.");
            yield return null;
            Gather();
            AccessDoor door = FindNamed("Tower Door").GetComponent<AccessDoor>();
            yield return WaitRealUntil(() => walkIn.Stage == "Walking In" || walkIn.Finished, 10f);
            Assert.IsTrue(walkIn.Played && GameplayHold.Active && FacilityUI.Current.IsCutscene, $"Arriving at the start plays the walk in, as a cutscene. Stage {walkIn.Stage}");
            Assert.AreEqual(walkIn.StartAt.position.x, X, 0.3f, "It starts on the tower's top landing.");
            Assert.Less(X, door.transform.position.x, "Inside the tower, the door ahead.");
            Assert.AreEqual(AccessDoor.DoorState.Open, door.State, "The tower door stands open.");
            yield return WaitForTheWalkIn();
            Assert.AreEqual(walkIn.StopAt.position.x, X, 0.1f, "They stop on the bridge, where control comes back.");
            Assert.IsTrue(player.enabled && player.IsGrounded && !player.ControlLocked, "Standing, with control.");
            Assert.IsFalse(GameplayHold.Active || FacilityUI.Current.IsCutscene, "The cutscene is over.");
            yield return WaitRealUntil(() => door.State == AccessDoor.DoorState.Closed, 3f);
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The door has shut behind them.");
            Assert.IsTrue(door.IsLocked, "And stays locked.");

            // The reveal: the camera holds far back over the start of the bridge, and comes closer for the run.
            yield return WaitReal(1f);
            float revealDistance = -Camera.main.transform.position.z;
            Assert.Greater(revealDistance, 36f, $"Wide for the reveal. Camera at {Camera.main.transform.position}");
            TeleportToFeet(new Vector3(-15f, 0f, 0f));
            yield return WaitReal(3f);
            float runDistance = -Camera.main.transform.position.z;
            Assert.Less(runDistance, revealDistance - 4f, $"Closer for the run. Camera at {Camera.main.transform.position}");
            Assert.AreEqual(BridgeCollapse.CollapseState.Waiting, TheCollapse().State, "Nothing falls before the collapse trigger.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level07_FallingBridge_TheObservationPoint_LooksDownIntoTheChasm_AsAFigureFalls_ThenGivesControlBack()
        {
            yield return Load(Level07);
            ObservationPoint point = FindNamed("Observation Point (the chasm)").GetComponent<ObservationPoint>();
            FallingFigures figures = Object.FindAnyObjectByType<FallingFigures>(FindObjectsInactive.Include);
            TeleportToFeet(new Vector3(point.transform.position.x, 0f, 0f));
            yield return WaitRealUntil(() => point.IsAvailable, 3f);
            Assert.IsTrue(point.IsAvailable, $"The point is offered on the bridge. At {player.transform.position}");
            int dropped = figures.Dropped;
            yield return Tap(keyboard.eKey);
            yield return WaitReal(0.2f);
            Assert.IsTrue(point.IsObserving, "Observe looks out over the chasm.");
            Assert.Greater(figures.Dropped, dropped, "A figure falls as the view opens.");
            Assert.IsTrue(player.ControlLocked, "The protagonist waits while observing.");
            yield return WaitReal(2f);
            Assert.AreEqual("CM Observation Camera", ActiveCamera(), "The observation camera has the view.");
            Assert.Less(Camera.main.transform.forward.y, -0.3f, $"It looks down into the chasm. Forward {Camera.main.transform.forward}");
            Assert.Greater(Camera.main.transform.forward.y, -0.7f, $"But not straight down: from about 30 degrees the fire reads as flames, not as flat strips. Forward {Camera.main.transform.forward}");
            int firesInView = 0;
            foreach (PitFire fire in Object.FindObjectsByType<PitFire>(FindObjectsSortMode.None))
            {
                Vector3 view = Camera.main.WorldToViewportPoint(fire.transform.position + Vector3.up * (fire.FlameHeight * 0.5f));
                firesInView += view.z > 0f && view.x > 0.05f && view.x < 0.95f && view.y > 0.05f && view.y < 0.95f ? 1 : 0;
            }

            Assert.Greater(firesInView, 0, "The fire in the pit is in the view.");
            yield return Tap(keyboard.eKey);
            yield return WaitReal(1.5f);
            Assert.IsFalse(point.IsObserving, "Observe again returns.");
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), "The follow camera is back.");
            Assert.IsFalse(player.ControlLocked, "Control is back.");
            Assert.AreEqual(BridgeCollapse.CollapseState.Waiting, TheCollapse().State, "Observing never starts the collapse.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level07_FallingBridge_TheRun_GapsOpenAhead_TheLastSpanSags_TheLeapIsSlowed_UpTheWallToTheCheckpoint()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            SlowMotionMoment leap = FindNamed("Slow Motion (the final leap)").GetComponent<SlowMotionMoment>();
            Assert.AreEqual(BridgeCollapse.CollapseState.Waiting, collapse.State, "The bridge waits for the player.");

            // The jumps: off the span before each gap piece, then off the end of the last span.
            var gaps = new List<int>();
            int last = -1;
            for (int i = 0; i < collapse.PieceCount; i++)
            {
                if (collapse.KindOf(i) == BridgeCollapse.PieceKind.Gap)
                {
                    gaps.Add(i);
                }
                else if (collapse.KindOf(i) == BridgeCollapse.PieceKind.Last)
                {
                    last = i;
                }
            }

            Assert.AreEqual(6, gaps.Count, "Six gaps open ahead of the run.");
            Assert.GreaterOrEqual(last, 0, "The bridge has a last span.");
            gaps.Sort((a, b) => collapse.LeftOf(a).CompareTo(collapse.LeftOf(b)));

            TeleportToFeet(new Vector3(-17.5f, 0f, 0f));
            SkipTheDroneEncounter();
            yield return WaitReal(0.5f);
            yield return HoldRun();
            yield return WaitRealUntil(() => collapse.HasStarted, 3f);
            Assert.IsTrue(collapse.HasStarted, "Running into the trigger starts the collapse.");

            // The impact's near figure: in front of the bridge, in the frame while the camera runs, and clear of the player.
            FallingFigures figures = Object.FindAnyObjectByType<FallingFigures>(FindObjectsInactive.Include);
            yield return WaitReal(0.6f);
            int near = 0;
            foreach (GameObject body in figures.ForegroundFalling())
            {
                near++;
                Vector3 figureView = Camera.main.WorldToViewportPoint(body.transform.position);
                Vector3 playerView = Camera.main.WorldToViewportPoint(player.transform.position + Vector3.up);
                Assert.Less(body.transform.position.z, -8f, "The near figure falls in front of the bridge.");
                Assert.That(figureView.x, Is.InRange(0.02f, 0.98f), $"It is still in the frame 0.6 s after the impact: at {figureView.x:F2} across.");
                Assert.Greater(Mathf.Abs(figureView.x - playerView.x), 0.25f, $"And clear of the player: figure at {figureView.x:F2}, player at {playerView.x:F2}.");
            }

            Assert.AreEqual(1, near, "One near figure falls at the impact.");

            float cameraOnTheRun = 0f;
            for (int g = 0; g < gaps.Count; g++)
            {
                int gap = gaps[g];
                float edge = collapse.LeftOf(gap);
                float far = collapse.RightOf(gap);
                yield return WaitRealUntil(() => X >= edge - 0.6f || player.transform.position.y < -3f, 8f);
                Assert.Greater(player.transform.position.y, -3f, $"Still on the bridge before gap {g + 1}. At {player.transform.position}; front {collapse.FrontX:F1}; {Describe()}");
                Assert.IsTrue(collapse.IsDown(gap), $"Gap {g + 1} (x {edge:F1} to {far:F1}) has opened ahead of the player.");
                if (g == gaps.Count - 2)
                {
                    cameraOnTheRun = Camera.main.transform.position.z;
                }

                yield return Tap(keyboard.wKey);
                yield return WaitRealUntil(() => (player.IsGrounded && X > far + 0.3f) || player.transform.position.y < -3f, 3f);
                Assert.IsTrue(player.IsGrounded && X > far, $"Gap {g + 1} ({far - edge:F1} m) is cleared at a run. At {player.transform.position}");
            }

            Assert.AreEqual(2f, collapse.SagOf(last), 0.3f, "The last span has lurched down.");
            float leapEdge = collapse.RightOf(last);
            yield return WaitRealUntil(() => X >= leapEdge - 0.6f || player.transform.position.y < -4f, 4f);
            float cameraBeforeLeap = Camera.main.transform.position.z;
            Assert.Greater(cameraBeforeLeap, cameraOnTheRun + 2.5f, $"The camera has pushed in over the last stretch: z {cameraOnTheRun:F1} to {cameraBeforeLeap:F1}.");
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => leap.IsActive, 1f);
            Assert.IsTrue(leap.IsActive, $"The final leap is slowed. At {player.transform.position}; {Describe()}");
            yield return WaitReal(0.3f);
            Assert.Less(Time.timeScale, 0.6f, "Time slows over the leap.");
            Assert.IsTrue(collapse.IsDown(last), "The last span falls as the player leaves it.");

            bool wallRun = false;
            yield return WaitRealUntil(() =>
            {
                wallRun |= player.IsWallRunning;
                return (player.IsGrounded && player.transform.position.y > 11f) || player.transform.position.y < -9f;
            }, 12f);
            yield return ReleaseAll();
            Assert.IsTrue(wallRun, "The leap catches the wall and runs up it.");
            Assert.Greater(player.transform.position.y, 11f, $"Up on the platform. At {player.transform.position}");
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Normal time comes back.");
            Assert.AreEqual(0.02f, Time.fixedDeltaTime, 0.0001f, "The physics step comes back.");
            Assert.IsTrue(session.Sections[2].Area.Contains(player.transform.position + Vector3.up), $"The platform is the checkpoint. At {player.transform.position}");
            yield return WaitRealUntil(() => collapse.State == BridgeCollapse.CollapseState.Done, 6f);
            Assert.AreEqual(BridgeCollapse.CollapseState.Done, collapse.State, "Every piece still standing follows the last span down.");

            // The gear train goes with it: every part falls far below the frame before it is hidden.
            FailingMachinery machinery = Object.FindAnyObjectByType<FailingMachinery>(FindObjectsInactive.Include);
            var trainParts = new List<Transform>();
            for (int i = 0; i < machinery.StretchCount; i++)
            {
                foreach (Transform part in machinery.RootOf(i))
                {
                    trainParts.Add(part);
                }
            }

            var lastSeen = new Dictionary<Transform, Vector3>();
            yield return WaitRealUntil(() =>
            {
                bool anyLeft = false;
                foreach (Transform part in trainParts)
                {
                    if (part.gameObject.activeSelf)
                    {
                        anyLeft = true;
                        lastSeen[part] = part.position;
                    }
                }

                return !anyLeft;
            }, 10f);
            int stillUp = 0;
            foreach (Transform part in trainParts)
            {
                stillUp += part.gameObject.activeSelf ? 1 : 0;
            }

            Assert.AreEqual(0, stillUp, "Every part of the train has fallen out of sight.");
            foreach (KeyValuePair<Transform, Vector3> seen in lastSeen)
            {
                Assert.Less(seen.Value.y, -80f, $"'{seen.Key.name}' fell far down before it was hidden: last seen at y {seen.Value.y:F1}.");
                Assert.Less(Camera.main.WorldToViewportPoint(seen.Value).y, 0f, $"'{seen.Key.name}' was out of the frame when it was hidden.");
            }

            // From here a fall returns the player to the platform, and the bridge stays down.
            Teleport(new Vector3(60f, -11f, 0f));
            yield return WaitRealUntil(() => player.IsGrounded && player.transform.position.y > 11f && !FacilityUI.Current.IsReturning, 8f);
            Assert.Greater(player.transform.position.y, 11f, $"A fall after the leap returns to the platform. At {player.transform.position}");
            Assert.AreEqual(BridgeCollapse.CollapseState.Done, collapse.State, "The bridge stays down.");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator Level07_FallingBridge_EveryAttempt_RunFlashes_TheFlytrapCirclesWithALivingBody_AndTheLeapIsSlowed()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            List<int> gaps = GapsOf(collapse, out int last);
            SlowMotionMoment leap = FindNamed("Slow Motion (the final leap)").GetComponent<SlowMotionMoment>();
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            Transform flight = FindNamed(L07Flytrap).transform;
            Assert.AreEqual(1, flight.childCount, "There is only one Venus Flytrap, as in Level 3.");
            Assert.AreEqual(0, flight.GetComponentsInChildren<Collider>(true).Length, "The Flytrap blocks nothing and hurts nobody.");
            Transform flytrap = flight.GetChild(0);
            var joints = flytrap.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            string[] moving = { "Hips", "Spine", "Chest", "Head", "UpperArm_L", "UpperArm_R", "Forearm_L", "Forearm_R", "Thigh_L", "Thigh_R", "Shin_L", "Shin_R", "PlantHead", "Vine5" };
            TeleportToFeet(new Vector3(-17.5f, 0f, 0f));
            SkipTheDroneEncounter();
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                yield return WaitReal(0.5f);
                Assert.IsFalse(flight.gameObject.activeSelf, $"Attempt {attempt}: no Flytrap before the bridge falls.");
                Assert.AreNotEqual("Run", guide.CurrentHint, $"Attempt {attempt}: no RUN before the bridge falls.");
                yield return HoldRun();
                yield return WaitRealUntil(() => collapse.HasStarted, 3f);
                Assert.AreEqual(attempt, collapse.Attempts);
                float began = Time.time;

                Vector3 low = Vector3.one * 99f, high = Vector3.one * -99f;
                var rested = new Dictionary<string, Quaternion>();
                var swing = moving.ToDictionary(name => name, name => 0f);
                float hipsLow = 99f, hipsHigh = -99f, jump = 0f, lastYaw = float.NaN;

                float promptSince = -1f, promptFor = 0f, dimmest = 1f, brightest = 0f, flapLow = 999f, flapHigh = -999f, closeFor = 0f, overPlayerFor = 0f, shownFor = 0f, inViewFor = 0f, circleFor = 0f, circleSeenFor = 0f, circleAbove = 0f, circleBelow = 0f, circleSide = 0f, bodySeenFor = 0f;
                Animator path = flight.GetComponent<Animator>();
                Renderer body = flytrap.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.bounds.size.sqrMagnitude).First();
                Transform hinge = joints["Hinge_Top_R"];
                var over = new System.Text.StringBuilder();
                System.Action watch = () =>
                {
                    if (guide.CurrentHint == "Run")
                    {
                        Assert.IsFalse(player.ControlLocked, "RUN only with the controls in hand.");
                        promptSince = promptSince < 0f ? Time.time : promptSince;
                        promptFor = Time.time - promptSince;
                        foreach (UnityEngine.UI.Text label in guide.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                        {
                            if (label.text == "RUN" && promptFor > 0.3f)
                            {
                                dimmest = Mathf.Min(dimmest, label.color.a);
                                brightest = Mathf.Max(brightest, label.color.a);
                            }
                        }
                    }

                    Camera view = Camera.main;
                    Vector3 runner = view.WorldToViewportPoint(player.transform.position);
                    Vector3 at = flytrap.position - new Vector3(flight.position.x, 0f, 0f);
                    Vector3 seen = view.WorldToViewportPoint(flytrap.position);
                    bool inFrame = seen.x > 0f && seen.x < 1f && seen.y > 0f && seen.y < 1f;
                    closeFor += inFrame && at.z < -13f ? Time.deltaTime : 0f;
                    shownFor += flight.gameObject.activeInHierarchy ? Time.deltaTime : 0f;
                    inViewFor += flight.gameObject.activeInHierarchy && inFrame && seen.z > 1f ? Time.deltaTime : 0f;
                    bool circling = flight.gameObject.activeInHierarchy && !path.IsInTransition(0) && path.GetCurrentAnimatorStateInfo(0).IsName("Circle");
                    circleFor += circling ? Time.deltaTime : 0f;
                    circleSeenFor += circling && inFrame && seen.z > 1f ? Time.deltaTime : 0f;
                    Vector3 middle = view.WorldToViewportPoint(body.bounds.center);
                    bool middleIn = middle.z > 1f && middle.x > 0f && middle.x < 1f && middle.y > 0f && middle.y < 1f;
                    bodySeenFor += circling && middleIn ? Time.deltaTime : 0f;
                    circleAbove += circling && !middleIn && middle.y >= 1f ? Time.deltaTime : 0f;
                    circleBelow += circling && !middleIn && middle.y <= 0f ? Time.deltaTime : 0f;
                    circleSide += circling && !middleIn && middle.y > 0f && middle.y < 1f ? Time.deltaTime : 0f;
                    if (Time.time - began > 3.6f)
                    {
                        low = Vector3.Min(low, at);
                        high = Vector3.Max(high, at);
                        hipsLow = Mathf.Min(hipsLow, joints["Hips"].localPosition.y);
                        hipsHigh = Mathf.Max(hipsHigh, joints["Hips"].localPosition.y);
                        foreach (string name in moving)
                        {
                            if (!rested.ContainsKey(name))
                            {
                                rested[name] = joints[name].localRotation;
                            }

                            swing[name] = Mathf.Max(swing[name], Quaternion.Angle(rested[name], joints[name].localRotation));
                        }

                        float yaw = flytrap.eulerAngles.y;
                        jump = float.IsNaN(lastYaw) || Time.deltaTime > 0.05f ? jump : Mathf.Max(jump, Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)));
                        lastYaw = yaw;
                    }

                    // Its whole body against the player's whole body, as they stand in the frame.
                    float flyerHigh = Mathf.Abs(view.WorldToViewportPoint(flytrap.position + view.transform.up * 1.15f).y - seen.y);
                    float playerHigh = Mathf.Abs(view.WorldToViewportPoint(player.transform.position + view.transform.up).y - view.WorldToViewportPoint(player.transform.position).y);
                    float flyerWide = flyerHigh * 0.45f / view.aspect, playerWide = playerHigh * 0.4f / view.aspect;
                    if (at.z < 0f && Mathf.Abs(seen.x - runner.x) < flyerWide + playerWide && Mathf.Abs(seen.y - runner.y) < flyerHigh + playerHigh)
                    {
                        overPlayerFor += Time.deltaTime;
                        over.Append($"{Time.time - began:F2} s, {at}, runner at {runner}; ");
                    }

                    float flap = Mathf.DeltaAngle(0f, hinge.localEulerAngles.y);
                    flapLow = Mathf.Min(flapLow, flap);
                    flapHigh = Mathf.Max(flapHigh, flap);
                };

                foreach (int gap in gaps)
                {
                    float edge = collapse.LeftOf(gap), far = collapse.RightOf(gap);
                    yield return WaitRealUntil(() => { watch(); return X >= edge - 0.6f || player.transform.position.y < -3f; }, 8f);
                    yield return Tap(keyboard.wKey);
                    yield return WaitRealUntil(() => { watch(); return (player.IsGrounded && X > far + 0.3f) || player.transform.position.y < -3f; }, 3f);
                    Assert.IsTrue(player.IsGrounded && X > far, $"Attempt {attempt}: the gap at {edge:F0} is cleared. At {player.transform.position}");
                }

                float leapEdge = collapse.RightOf(last);
                yield return WaitRealUntil(() => { watch(); return X >= leapEdge - 0.6f || player.transform.position.y < -4f; }, 4f);
                Debug.Log($"[Measure] L07 attempt {attempt}: RUN for {promptFor:F2} s, opacity {dimmest:F2} to {brightest:F2}; wing {flapLow:F0} to {flapHigh:F0} degrees; close to the camera {closeFor:F2} s, over the player {overPlayerFor:F2} s, in the frame {inViewFor:F1} of {shownFor:F1} s (circling {circleSeenFor:F1} of {circleFor:F1} s; the middle of her body {bodySeenFor:F1} s, out above {circleAbove:F1}, below {circleBelow:F1}, to the side {circleSide:F1}); path {low} to {high}; body lift {hipsHigh - hipsLow:F2}, quickest turn in a frame {jump:F1}; joints {string.Join(", ", swing.Select(j => $"{j.Key} {j.Value:F0}"))}; run {Time.time - began:F1} s; over the player: {over}");
                yield return Tap(keyboard.wKey);
                yield return WaitRealUntil(() => leap.IsActive, 1f);
                Assert.IsTrue(leap.IsActive, $"Attempt {attempt}: the final leap is slowed. At {player.transform.position}");
                float hiddenBefore = overPlayerFor, leapFrom = Time.realtimeSinceStartup, slowest = 1f;
                yield return WaitRealUntil(() => { watch(); slowest = Mathf.Min(slowest, Time.timeScale); return Time.realtimeSinceStartup > leapFrom + 0.8f; }, 2f);
                Debug.Log($"[Measure] L07 attempt {attempt}: over the player in the leap {overPlayerFor - hiddenBefore:F2} s");
                Assert.Less(overPlayerFor - hiddenBefore, 0.05f, $"Attempt {attempt}: the player is in plain sight in the final leap. {over}");
                Assert.Less(slowest, 0.6f, $"Attempt {attempt}: time slows over the leap.");
                Assert.That(promptFor, Is.InRange(0.8f, 2.5f), $"Attempt {attempt}: RUN is seen, and goes once the player runs.");
                Assert.Less(dimmest, 0.6f, $"Attempt {attempt}: RUN flashes: opacity {dimmest:F2} to {brightest:F2}.");
                Assert.Greater(brightest, 0.85f, $"Attempt {attempt}: RUN flashes: opacity {dimmest:F2} to {brightest:F2}.");
                Assert.Greater(flapHigh - flapLow, 50f, $"Attempt {attempt}: the wings beat in play: {flapLow:F0} to {flapHigh:F0} degrees.");
                foreach (string name in moving)
                {
                    Assert.Greater(swing[name], 6f, $"Attempt {attempt}: the body is alive: {name} moves in flight.");
                }

                Assert.Greater(hipsHigh - hipsLow, 0.1f, $"Attempt {attempt}: each wing beat lifts the body.");
                Assert.Less(jump, 25f, $"Attempt {attempt}: it turns, and never flips round in one frame.");
                Assert.Less(low.z, -15f, $"Attempt {attempt}: it comes close to the camera.");
                Assert.Greater(high.z, 5f, $"Attempt {attempt}: and goes behind the bridge.");
                Assert.Less(low.y, -5f, $"Attempt {attempt}: under it.");
                Assert.Greater(high.y, 3f, $"Attempt {attempt}: and over it.");
                Assert.That(closeFor, Is.InRange(0.5f, 4f), $"Attempt {attempt}: for a moment only.");
                Assert.Greater(circleFor, 3f, $"Attempt {attempt}: she circles during the run ({circleFor:F1} s).");
                // Her loop is taller than the frame at her distance: she dips under it for about a second in the swoop past the
                // camera. Flying higher hides the player in the final leap (tried 20 Dec), so the frame keeps most of the circle.
                Assert.Greater(circleSeenFor, circleFor * 0.75f, $"Attempt {attempt}: from the gameplay camera she is seen for most of her circling: {circleSeenFor:F1} of {circleFor:F1} s.");
                Assert.Greater(inViewFor, shownFor * 0.6f, $"Attempt {attempt}: and for most of the run, rising in and dropping out included: {inViewFor:F1} of {shownFor:F1} s.");
                Assert.Less(overPlayerFor, 0.6f, $"Attempt {attempt}: the player is not hidden for long.");

                // Letting go in the air: the fall restarts the run, in normal time, with everything put away.
                yield return ReleaseAll();
                yield return WaitRealUntil(() => collapse.State == BridgeCollapse.CollapseState.Waiting && player.IsGrounded && !FacilityUI.Current.IsReturning, 14f);
                Assert.AreEqual(BridgeCollapse.CollapseState.Waiting, collapse.State, $"Attempt {attempt}: the fall puts the bridge back. At {player.transform.position}");
                Assert.AreEqual(1f, Time.timeScale, 0.001f, $"Attempt {attempt}: normal time after the restart.");
                Assert.AreEqual(0.02f, Time.fixedDeltaTime, 0.0001f);
                Assert.IsFalse(flight.gameObject.activeSelf, $"Attempt {attempt}: the Flytrap is gone with the restart.");
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level07_FallingBridge_StandingStill_TheSpanFallsUnderThePlayer_AndTheFallPutsTheWholeBridgeBack()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            FallingFigures figures = Object.FindAnyObjectByType<FallingFigures>(FindObjectsInactive.Include);
            TeleportToFeet(new Vector3(-17.5f, 0f, 0f));
            SkipTheDroneEncounter();
            yield return WaitReal(0.4f);
            Assert.AreEqual(0, figures.DroppedForeground, "Arriving past the reveal's marks, not walking over them, drops no near figure.");
            yield return HoldRun();
            yield return WaitRealUntil(() => collapse.HasStarted, 3f);
            Assert.IsTrue(collapse.HasStarted, "Running into the trigger starts the collapse.");
            Assert.AreEqual(1, collapse.Attempts);
            Assert.AreEqual(1, figures.DroppedForeground, "A near figure falls at the impact.");
            yield return WaitRealUntil(() => X >= -7f, 2f);
            yield return ReleaseAll();

            // Standing on the span ahead of the impact: the front comes on, the span falls, and so does the player.
            yield return WaitRealUntil(() => player.transform.position.y < -3f, 8f);
            Assert.Less(player.transform.position.y, -3f, $"Standing still is caught. At {player.transform.position}, front {collapse.FrontX:F1}");
            Assert.Greater(collapse.Fallen, 0, "Pieces have fallen.");
            yield return WaitRealUntil(() => collapse.State == BridgeCollapse.CollapseState.Waiting, 8f);
            Assert.AreEqual(BridgeCollapse.CollapseState.Waiting, collapse.State, "The fall puts the bridge back.");
            yield return WaitRealUntil(() => player.IsGrounded && !FacilityUI.Current.IsReturning, 6f);
            yield return WaitReal(0.3f);
            Assert.AreEqual(-17.5f, X, 0.6f, $"The run starts again from its start. At {player.transform.position}");
            Assert.AreEqual(0, collapse.Fallen, "Nothing is down.");
            yield return WaitReal(0.7f);
            Assert.AreEqual(1, figures.DroppedForeground, "The restart drops no near figure: only crossing a mark does.");
            for (int i = 0; i < collapse.PieceCount; i++)
            {
                string piece = collapse.BodyOf(i).name;
                Assert.IsFalse(collapse.IsDown(i) || collapse.IsStraining(i), $"'{piece}' is back.");
                float middle = (collapse.LeftOf(i) + collapse.RightOf(i)) * 0.5f;
                Assert.AreEqual(collapse.TopOf(i), FloorBelow(middle, 3f), 0.05f, $"'{piece}' can be stood on again.");
            }

            // And it collapses again.
            yield return HoldRun();
            yield return WaitRealUntil(() => collapse.HasStarted, 3f);
            yield return ReleaseAll();
            Assert.AreEqual(2, collapse.Attempts, "The next attempt starts the collapse again.");
        }

        // The gaps in collapse order, left to right.
        private static List<int> GapsOf(BridgeCollapse collapse, out int last)
        {
            var gaps = new List<int>();
            last = -1;
            for (int i = 0; i < collapse.PieceCount; i++)
            {
                if (collapse.KindOf(i) == BridgeCollapse.PieceKind.Gap)
                {
                    gaps.Add(i);
                }
                else if (collapse.KindOf(i) == BridgeCollapse.PieceKind.Last)
                {
                    last = i;
                }
            }

            gaps.Sort((a, b) => collapse.LeftOf(a).CompareTo(collapse.LeftOf(b)));
            return gaps;
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level07_FallingBridge_WalkingThroughTheCollapse_EvenJumpingEveryGap_NeverReachesTheLastSpan()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            List<int> gaps = GapsOf(collapse, out int last);
            TeleportToFeet(new Vector3(-17.5f, 0f, 0f));
            SkipTheDroneEncounter();
            yield return WaitReal(0.4f);

            // Walking (no Shift) into the trigger, then jumping every opening as it comes.
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => collapse.HasStarted, 3f);
            Assert.IsTrue(collapse.HasStarted, "Walking into the trigger starts the collapse too.");
            float furthest = X;
            float end = Time.realtimeSinceStartup + 14f;
            while (Time.realtimeSinceStartup < end && player.transform.position.y > -3f)
            {
                furthest = Mathf.Max(furthest, X);
                bool atEdge = false;
                foreach (int gap in gaps)
                {
                    atEdge |= X >= collapse.LeftOf(gap) - 0.6f && X < collapse.LeftOf(gap);
                }

                if (atEdge && player.IsGrounded)
                {
                    yield return Tap(keyboard.wKey);
                }
                else
                {
                    yield return null;
                }
            }

            yield return ReleaseAll();
            Assert.Less(player.transform.position.y, -3f, $"A walker falls. At {player.transform.position}; front {collapse.FrontX:F1}; gave way {collapse.GiveWays}");
            Assert.Less(furthest, collapse.LeftOf(last), $"And never reaches the last span: furthest x {furthest:F1}, last span from {collapse.LeftOf(last):F1}.");
            yield return WaitRealUntil(() => collapse.State == BridgeCollapse.CollapseState.Waiting && player.IsGrounded && !FacilityUI.Current.IsReturning, 10f);
            Assert.AreEqual(-17.5f, X, 0.6f, $"The run starts again from its start. At {player.transform.position}");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level07_FallingBridge_EasingOffToAWalk_TheSpanUnderThePlayerGivesWay()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            List<int> gaps = GapsOf(collapse, out _);
            TeleportToFeet(new Vector3(-17.5f, 0f, 0f));
            SkipTheDroneEncounter();
            yield return WaitReal(0.4f);
            yield return HoldRun();
            yield return WaitRealUntil(() => collapse.HasStarted, 3f);
            Assert.IsTrue(collapse.HasStarted, "Running into the trigger starts the collapse.");

            // Over the first gap at a run, as the run test does.
            int first = gaps[0];
            yield return WaitRealUntil(() => X >= collapse.LeftOf(first) - 0.6f || player.transform.position.y < -3f, 6f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => (player.IsGrounded && X > collapse.RightOf(first) + 0.3f) || player.transform.position.y < -3f, 3f);
            Assert.IsTrue(player.IsGrounded && X > collapse.RightOf(first), $"The first gap is cleared at a run. At {player.transform.position}");
            Assert.AreEqual(0, collapse.GiveWays, "Running never makes the bridge give way.");

            // Then Shift comes off: still moving, but walking.
            Release(keyboard.leftShiftKey);
            float eased = Time.realtimeSinceStartup;
            yield return WaitRealUntil(() => collapse.GiveWays > 0 || player.transform.position.y < -3f, 3f);
            float after = Time.realtimeSinceStartup - eased;
            Assert.AreEqual(1, collapse.GiveWays, $"The span under a walker gives way. Walk meter {collapse.WalkMeter:F2}; at {player.transform.position}");
            Assert.That(after, Is.InRange(collapse.WalkGrace - 0.1f, collapse.WalkGrace + 0.6f), $"About {collapse.WalkGrace:F1} s of walking is allowed: it gave way after {after:F2} s.");
            yield return WaitRealUntil(() => player.transform.position.y < -3f, 3f);
            yield return ReleaseAll();
            Assert.Less(player.transform.position.y, -3f, $"And the walker falls with it. At {player.transform.position}");
            Assert.Less(X, collapse.RightOf(gaps[1]), $"Well before the next gaps. At {player.transform.position}");
            yield return WaitRealUntil(() => collapse.State == BridgeCollapse.CollapseState.Waiting, 8f);
            Assert.AreEqual(0, collapse.Fallen, "The fall puts the bridge back.");
            Assert.AreEqual(0f, collapse.WalkMeter, 0.001f, "And the walk meter.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level07_FallingBridge_TheGearTrain_TurnsAsOne_BreaksInStages_StaysOffTheRoute_AndComesBackAfterAFall()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            FailingMachinery machinery = Object.FindAnyObjectByType<FailingMachinery>(FindObjectsInactive.Include);
            TransportLine line = Object.FindAnyObjectByType<TransportLine>(FindObjectsInactive.Include);
            Assert.NotNull(machinery, "The level has its gear train.");
            Assert.NotNull(line, "And its transport line.");
            Assert.GreaterOrEqual(machinery.StretchCount, 10, "The train runs the length of the chasm.");
            for (int i = 1; i < machinery.StretchCount; i++)
            {
                Assert.AreEqual(machinery.RightOf(i - 1), machinery.LeftOf(i), 0.01f, $"Stretch {i + 1} carries on where stretch {i} ends.");
            }

            // Nothing in the machinery can be stood on or run into.
            int solid = 0;
            foreach (Collider part in machinery.GetComponentsInChildren<Collider>(true))
            {
                solid += part.enabled ? 1 : 0;
            }

            Assert.AreEqual(0, solid, "No collider in the machinery is on.");

            // Turning as one: every stretch at the same angle, and moving.
            float start = machinery.AngleOf(0);
            yield return WaitReal(0.5f);
            Assert.AreNotEqual(start, machinery.AngleOf(0), "The train turns.");
            for (int i = 1; i < machinery.StretchCount; i++)
            {
                Assert.AreEqual(machinery.AngleOf(0), machinery.AngleOf(i), 0.01f, $"Stretch {i + 1} turns with the rest.");
            }

            var rest = new List<Vector3>();
            var parts = new List<Transform>();
            for (int i = 0; i < machinery.StretchCount; i++)
            {
                foreach (Transform part in machinery.RootOf(i))
                {
                    parts.Add(part);
                    rest.Add(part.position);
                }
            }

            // The collapse: run in, then stand still and fall with the span.
            TeleportToFeet(new Vector3(-17.5f, 0f, 0f));
            SkipTheDroneEncounter();
            yield return WaitReal(0.4f);
            yield return HoldRun();
            yield return WaitRealUntil(() => collapse.HasStarted, 3f);
            yield return WaitRealUntil(() => X >= -7f, 2f);
            yield return ReleaseAll();

            float nearest = float.MaxValue;
            float backwards = float.MinValue;
            int brokenWhileStanding = 0;
            yield return WaitRealUntil(() =>
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    nearest = Mathf.Min(nearest, parts[i].position.z);
                    backwards = Mathf.Max(backwards, parts[i].position.z - rest[i].z);
                }

                brokenWhileStanding = Mathf.Max(brokenWhileStanding, machinery.Broken);
                return player.transform.position.y < -3f && machinery.Broken > 0;
            }, 8f);
            Assert.Greater(brokenWhileStanding, 0, $"A stretch of the train breaks as the front comes on. Front {collapse.FrontX:F1}");
            Assert.Less(brokenWhileStanding, machinery.StretchCount, "Not all at once: the train fails in stages.");
            Assert.Greater(nearest, 8f, $"Falling machinery stays deep in the chasm, nearest z {nearest:F1}.");
            Assert.LessOrEqual(backwards, 0.01f, $"And never moves back into the wall right behind it: {backwards:F2} m at most.");

            yield return WaitRealUntil(() => collapse.State == BridgeCollapse.CollapseState.Waiting && machinery.Broken == 0, 10f);
            Assert.AreEqual(0, machinery.Broken, "The fall puts the train back.");
            Assert.AreEqual(0, line.Fallen, "And the line's carriers.");
            for (int i = 0; i < line.Count; i++)
            {
                Assert.IsFalse(line.IsFalling(i) || line.HatchOpen(i), $"Carrier {i + 1} hangs on the rail again, shut.");
            }

            for (int i = 0; i < parts.Count; i++)
            {
                Assert.AreEqual(0f, Vector3.Distance(rest[i], parts[i].position), 0.01f, $"'{parts[i].name}' is back where it was.");
            }

            yield return WaitReal(0.3f);
            for (int i = 1; i < machinery.StretchCount; i++)
            {
                Assert.AreEqual(machinery.AngleOf(0), machinery.AngleOf(i), 0.01f, $"Stretch {i + 1} turns with the rest again.");
            }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Level07_FallingBridge_Figures_FallFromTheLineAndFromAbove_SomeLimp_NeverSolid_AndTheNearOneStaysClearOfThePlayer()
        {
            yield return Load(Level07);
            FallingFigures figures = Object.FindAnyObjectByType<FallingFigures>(FindObjectsInactive.Include);
            Assert.GreaterOrEqual(figures.Moments.Count, 3, "Three near figures are authored.");
            FallingFigures.ForegroundMoment reveal = null;
            foreach (FallingFigures.ForegroundMoment moment in figures.Moments)
            {
                if (!moment.atCollapse && (reveal == null || moment.atX < reveal.atX))
                {
                    reveal = moment;
                }
            }

            // Walking over the first mark drops the near figure, on the side away from the player.
            TeleportToFeet(new Vector3(reveal.atX - 3f, 0f, 0f));
            yield return WaitReal(0.5f);
            int near = figures.DroppedForeground;
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => figures.DroppedForeground > near, 3f);
            Vector3 view = Camera.main.WorldToViewportPoint(player.transform.position + Vector3.up);
            yield return ReleaseAll();
            Assert.Greater(figures.DroppedForeground, near, $"Crossing x {reveal.atX} drops a near figure.");
            Assert.Greater(Mathf.Abs(figures.LastForegroundViewportX - view.x), 0.3f, $"It falls clear of the player: figure at {figures.LastForegroundViewportX:F2} of the frame, player at {view.x:F2}.");

            // For a while: the background figures, watched every frame.
            float closest = float.MaxValue;
            float nearDepth = float.MinValue;
            yield return WaitRealUntil(() =>
            {
                foreach (GameObject body in figures.BackgroundFalling())
                {
                    closest = Mathf.Min(closest, Mathf.Abs(body.transform.position.z));
                }

                foreach (GameObject body in figures.ForegroundFalling())
                {
                    nearDepth = Mathf.Max(nearDepth, body.transform.position.z);
                }

                int fromAbove = figures.Dropped - figures.DroppedFromLine - figures.DroppedForeground;
                return figures.DroppedFromLine > 0 && fromAbove > 0 && figures.DroppedLimp > 0 && figures.DroppedLimp < figures.Dropped && figures.Dropped >= 6;
            }, 25f);
            Assert.Greater(figures.DroppedFromLine, 0, "Figures drop out of the line's carriers.");
            Assert.Greater(figures.Dropped - figures.DroppedFromLine - figures.DroppedForeground, 0, "And into the frame from above.");
            Assert.Greater(figures.DroppedLimp, 0, "Some fall limp.");
            Assert.Less(figures.DroppedLimp, figures.Dropped, "Some fall in the freefall pose.");
            Assert.Greater(closest, 5f, $"No background figure comes near the route: closest |z| {closest:F1}.");
            Assert.Less(nearDepth, -8f, $"The near figure stays in front of the route: deepest z {nearDepth:F1}.");
            Assert.Greater(figures.SoundsPlayed, 0, "The figures are heard as they drop.");

            // Every figure, pooled or falling (the Active Area beside them is only the zone they fall in).
            int bodies = 0;
            int solid = 0;
            foreach (Animator body in figures.GetComponentsInChildren<Animator>(true))
            {
                bodies++;
                foreach (Collider part in body.GetComponentsInChildren<Collider>(true))
                {
                    solid += part.enabled ? 1 : 0;
                }
            }

            Assert.Greater(bodies, 6, "The figures are pooled under the dropper.");
            Assert.AreEqual(0, solid, "No figure can be touched.");
        }

        //==================== LEVEL 7: THE DRONE ENCOUNTER =====================
        [UnityTest, Timeout(120000)]
        public IEnumerator Level07_DroneEncounter_PastTheObservationPoint_TwoDronesCollide_FlyPast_BreakTheBridgeAtItsStart_AndTheRunCarriesOnToTheCheckpoint()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            List<int> gaps = GapsOf(collapse, out int last);
            GameObject encounter = FindNamed(L07Encounter);
            Assert.NotNull(encounter, "L07 has the drone encounter.");
            var director = encounter.GetComponent<UnityEngine.Playables.PlayableDirector>();
            GameObject droneA = encounter.transform.Find("Drone A Rig (animated)/Drone A").gameObject;
            GameObject droneB = encounter.transform.Find("Drone B Rig (animated)/Drone B").gameObject;
            GameObject collapseTrigger = FindNamed("Collapse Trigger");
            AudioSource music = FindNamed(L07Music).GetComponent<AudioSource>();
            Transform chest = player.transform;
            foreach (Transform bone in player.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "mixamorig:Spine2")
                {
                    chest = bone;
                }
            }

            int start = 0;
            for (int i = 1; i < collapse.PieceCount; i++)
            {
                if (collapse.LeftOf(i) < collapse.LeftOf(start))
                {
                    start = i;
                }
            }

            // The suspense music is on from the start of the level, from its quiet opening.
            Assert.IsTrue(music.isPlaying, "The suspense music plays from the start of L07.");
            Assert.Less(music.time, 30f, $"From its quiet opening: {music.time:F1} s in.");
            Assert.IsFalse(droneA.activeSelf || droneB.activeSelf, "No drone is out before the encounter.");

            // Running past the observation point: the encounter takes over as a cutscene.
            TeleportToFeet(new Vector3(-17.5f, 0f, 0f));
            yield return WaitReal(0.4f);
            Assert.AreNotEqual(UnityEngine.Playables.PlayState.Playing, director.state, "Standing by the observation point plays nothing.");
            yield return HoldRun();
            yield return WaitRealUntil(() => director.state == UnityEngine.Playables.PlayState.Playing, 3f);
            Assert.AreEqual(UnityEngine.Playables.PlayState.Playing, director.state, $"Running past the observation point plays the encounter. At {player.transform.position}");
            Assert.That(X, Is.InRange(-13.5f, -11f), "It starts on the first metres of the run, before the Collapse Trigger.");
            Assert.IsTrue(FacilityUI.Current.IsCutscene && player.ControlLocked, "As a cutscene: the protagonist stops and waits.");
            Assert.AreEqual(BridgeCollapse.CollapseState.Waiting, collapse.State, "The bridge still stands as the drones come in.");

            float closestPair = float.MaxValue;
            double closestPairAt = -1.0;
            float closestToProtagonist = float.MaxValue;
            bool flewPast = false;
            bool hunting = false;
            bool triggerStayedOff = true;
            double brokeAt = -1.0;
            float dronesAtBreak = float.MinValue;
            float musicAfterHit = -1f;
            float shakeOnReturn = 0f;
            double controlBackAt = -1.0;
            var cameras = new HashSet<string>();
            GameObject[] drones = { droneA, droneB };
            ParticleSystem sparks = encounter.transform.Find("Collision Sparks").GetComponent<ParticleSystem>();
            bool sparked = false;
            bool promptTooEarly = false;
            bool flytrapOut = false;
            TutorialGuide guide = Object.FindAnyObjectByType<TutorialGuide>(FindObjectsInactive.Include);
            GameObject flytrap = FindNamed(L07Flytrap);
            Assert.IsFalse(flytrap.activeSelf, "The Flytrap waits for the bridge to break.");
            yield return WaitRealUntil(() =>
            {
                bool playing = director.state == UnityEngine.Playables.PlayState.Playing;
                double t = director.time;
                string live = ActiveCamera();
                if (live != null)
                {
                    cameras.Add(live);
                }

                if (droneA.activeInHierarchy && droneB.activeInHierarchy)
                {
                    float pair = Vector3.Distance(droneA.transform.position, droneB.transform.position);
                    if (pair < closestPair)
                    {
                        closestPair = pair;
                        closestPairAt = t;
                    }
                }

                foreach (GameObject drone in drones)
                {
                    if (drone.activeInHierarchy)
                    {
                        closestToProtagonist = Mathf.Min(closestToProtagonist, Vector3.Distance(drone.transform.position, chest.position));
                        flewPast |= drone.transform.position.x < X - 3f;
                        hunting |= drone.GetComponent<SecurityDrone>().enabled;
                    }
                }

                // From the Timeline's first evaluation (the frame Play() is called, it has not run yet) to the clip that turns it back on.
                if (playing && t > 0.05 && t < 9.1)
                {
                    triggerStayedOff &= !collapseTrigger.activeSelf;
                }

                if (brokeAt < 0.0 && collapse.HasStarted)
                {
                    brokeAt = t;
                    dronesAtBreak = Mathf.Max(droneA.transform.position.x, droneB.transform.position.x);
                }

                if (musicAfterHit < 0f && playing && t > 3.3)
                {
                    musicAfterHit = music.time;
                }

                if (playing && t > 8.5 && Unity.Cinemachine.CinemachineImpulseManager.Instance.GetImpulseAt(Camera.main.transform.position, true, 1, out Vector3 shake, out Quaternion _))
                {
                    shakeOnReturn = Mathf.Max(shakeOnReturn, shake.magnitude);
                }

                if (playing && t > 1.0 && !player.ControlLocked)
                {
                    controlBackAt = t;
                }

                promptTooEarly |= guide.CurrentHint != null && player.ControlLocked;
                flytrapOut |= flytrap.activeInHierarchy;
                sparked |= playing && t > 3.2 && t < 4.0 && sparks.particleCount > 0;
                return controlBackAt >= 0.0 || !playing;
            }, 12f);

            bool sawApproach = false;
            bool sawBridgeStart = false;
            foreach (string seen in cameras)
            {
                sawApproach |= seen.StartsWith("CM Drones Approach");
                sawBridgeStart |= seen.StartsWith("CM Bridge Start");
            }

            Assert.GreaterOrEqual(controlBackAt, 0.0, $"Control comes back as the encounter ends. {Describe()}");
            Assert.That(controlBackAt, Is.InRange(8.8, 9.2), $"Once the break has been seen: {controlBackAt:F2} s after it began.");
            Assert.IsFalse(promptTooEarly, "RUN is never asked for while the cutscene holds the controls.");
            yield return WaitRealUntil(() => guide.CurrentHint == "Run", 0.5f);
            Assert.AreEqual("Run", guide.CurrentHint, "RUN is asked for as soon as control is back.");
            Assert.IsTrue(flytrapOut, "The Flytrap rises as the bridge breaks.");
            Assert.IsTrue(sparked, "The collision throws sparks.");
            Assert.IsFalse(collapse.FrontMoving, "The collapse waits while control comes back, so there is time to run.");
            Assert.IsTrue(collapse.IsDown(start), $"The collapse starts at the bridge start: '{collapse.BodyOf(start).name}' (from x {collapse.LeftOf(start):F1}) goes first.");
            Assert.AreEqual(1, collapse.Fallen, "And only there, for now.");
            Assert.Less(closestPair, 0.8f, $"The two drones meet head on: {closestPair:F2} m apart.");
            Assert.That(closestPairAt, Is.InRange(3.1, 3.3), $"At the collision, {closestPairAt:F2} s in.");
            Assert.IsTrue(flewPast, "Damaged, they fly past the protagonist towards the bridge start.");
            Assert.Greater(closestToProtagonist, 2f, $"Neither comes at the protagonist: closest {closestToProtagonist:F2} m.");
            Assert.IsFalse(hunting, "They are props: their hunting is off, so they never catch.");
            Assert.That(brokeAt, Is.InRange(5.5, 5.75), $"They break the bridge as they hit it, {brokeAt:F2} s in.");
            Assert.Less(dronesAtBreak, -23f, $"At its start, by the pier: drones at x {dronesAtBreak:F1}.");
            Assert.IsTrue(triggerStayedOff, "The Collapse Trigger waits out the cinematic, so only the drones start the collapse.");
            Assert.AreEqual(1, collapse.Attempts, "The collapse starts once.");
            Assert.GreaterOrEqual(musicAfterHit, 105f, $"At the collision the music jumps to its busiest part: {musicAfterHit:F1} s.");
            Assert.Greater(shakeOnReturn, 0.2f, $"The camera shakes as it comes back: {shakeOnReturn:F2}.");
            Assert.IsTrue(sawApproach && sawBridgeStart, $"The drone shot, then the bridge start shot: {string.Join(", ", cameras)}");
            Assert.IsFalse(FacilityUI.Current.IsCutscene, "The cutscene is over.");
            yield return WaitRealUntil(() => ActiveCamera() == "CM Follow Camera", 0.5f);
            Assert.AreEqual("CM Follow Camera", ActiveCamera(), "The follow camera has the protagonist again: side view, as before.");

            // The collapse begins at the bridge start and comes on towards the protagonist.
            float frontAtHandOver = collapse.FrontX;

            // Straight into the run: the keys held through the cutscene carry on, and the run is the one it always was.
            for (int g = 0; g < gaps.Count; g++)
            {
                int gap = gaps[g];
                float edge = collapse.LeftOf(gap);
                float far = collapse.RightOf(gap);
                yield return WaitRealUntil(() => X >= edge - 0.6f || player.transform.position.y < -3f, 8f);
                Assert.Greater(player.transform.position.y, -3f, $"Still on the bridge before gap {g + 1}. At {player.transform.position}; front {collapse.FrontX:F1}; {Describe()}");
                Assert.IsTrue(collapse.IsDown(gap), $"Gap {g + 1} (x {edge:F1} to {far:F1}) has opened ahead of the player.");
                yield return Tap(keyboard.wKey);
                yield return WaitRealUntil(() => (player.IsGrounded && X > far + 0.3f) || player.transform.position.y < -3f, 3f);
                Assert.IsTrue(player.IsGrounded && X > far, $"Gap {g + 1} ({far - edge:F1} m) is cleared at a run. At {player.transform.position}");
                Assert.Less(collapse.FrontX, X, $"The front stays behind the runner: front {collapse.FrontX:F1}, player {X:F1}.");
            }

            Assert.Greater(collapse.FrontX, frontAtHandOver + 20f, $"The collapse has come on behind the protagonist: front {frontAtHandOver:F1} to {collapse.FrontX:F1}.");
            float leapEdge = collapse.RightOf(last);
            yield return WaitRealUntil(() => X >= leapEdge - 0.6f || player.transform.position.y < -4f, 4f);
            yield return Tap(keyboard.wKey);
            bool wallRun = false;
            yield return WaitRealUntil(() =>
            {
                wallRun |= player.IsWallRunning;
                return (player.IsGrounded && player.transform.position.y > 11f) || player.transform.position.y < -9f;
            }, 12f);
            yield return ReleaseAll();
            Assert.IsTrue(wallRun, "The final leap still catches the wall and runs up it.");
            Assert.Greater(player.transform.position.y, 11f, $"Up on the platform. At {player.transform.position}");

            // There the music lets go.
            yield return WaitRealUntil(() => !music.isPlaying, 6f);
            Assert.IsFalse(music.isPlaying, "On the upper platform the music fades out.");
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Level07_DroneEncounter_ObservingFirst_ThenWalkingOn_PlaysItOnce_AndAfterAFallTheTriggerStartsTheCollapse()
        {
            yield return Load(Level07);
            BridgeCollapse collapse = TheCollapse();
            GameObject encounter = FindNamed(L07Encounter);
            var director = encounter.GetComponent<UnityEngine.Playables.PlayableDirector>();
            int plays = 0;
            director.played += _ => plays++;
            ObservationPoint point = FindNamed("Observation Point (the chasm)").GetComponent<ObservationPoint>();

            // Observing first: the encounter waits, and the observation works as it always has.
            TeleportToFeet(new Vector3(point.transform.position.x, 0f, 0f));
            yield return WaitRealUntil(() => point.IsAvailable, 3f);
            Assert.IsTrue(point.IsAvailable, $"The point is offered. At {player.transform.position}");
            yield return Tap(keyboard.eKey);
            yield return WaitReal(0.2f);
            Assert.IsTrue(point.IsObserving, "Observe looks out over the chasm.");
            yield return WaitReal(2f);
            Assert.AreEqual("CM Observation Camera", ActiveCamera(), "The observation camera has the view.");
            yield return Tap(keyboard.eKey);
            yield return WaitReal(1.5f);
            Assert.IsFalse(point.IsObserving || player.ControlLocked, "Observe again hands control back.");
            Assert.AreEqual(0, plays, "Observing never plays the encounter.");
            Assert.AreEqual(BridgeCollapse.CollapseState.Waiting, collapse.State, "Nor starts the collapse.");

            // Walking on past it plays the encounter.
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => plays > 0, 4f);
            Assert.AreEqual(1, plays, $"Leaving the observation point and walking on plays the encounter. At {player.transform.position}");
            yield return WaitRealUntil(() => collapse.HasStarted && !player.ControlLocked, 12f);
            Assert.IsTrue(collapse.HasStarted && !player.ControlLocked, "The drones start the collapse, and control comes back.");
            Assert.AreEqual(1, collapse.Attempts);

            // There is time to take it in: the front waits before it comes on.
            yield return ReleaseAll();
            float controlBack = Time.time;
            yield return WaitRealUntil(() => collapse.FrontMoving, 4f);
            Assert.That(Time.time - controlBack, Is.InRange(1.3f, 1.9f), $"The head start after the cutscene: {Time.time - controlBack:F2} s.");

            // Standing still on the span: caught, and the run starts again from its start.
            yield return WaitRealUntil(() => player.transform.position.y < -3f, 8f);
            Assert.Less(player.transform.position.y, -3f, $"Standing still is caught. At {player.transform.position}");
            yield return WaitRealUntil(() => collapse.State == BridgeCollapse.CollapseState.Waiting && player.IsGrounded && !FacilityUI.Current.IsReturning, 10f);
            Assert.AreEqual(-17.5f, X, 0.6f, $"The run starts again from its start. At {player.transform.position}");
            Assert.IsTrue(FindNamed("Collapse Trigger").activeSelf, "The Collapse Trigger is on again.");

            // The retry runs straight in: no second encounter, the Collapse Trigger starts the collapse as before.
            yield return HoldRun();
            yield return WaitRealUntil(() => collapse.HasStarted, 3f);
            Assert.IsTrue(collapse.HasStarted, "Running into the Collapse Trigger starts the collapse.");
            Assert.AreEqual(2, collapse.Attempts, "As the second attempt.");
            Assert.AreEqual(1, plays, "The encounter plays once per level load.");
            Assert.IsFalse(FacilityUI.Current.IsCutscene || player.ControlLocked, "The retry is no cutscene.");
            yield return ReleaseAll();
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

        [UnityTest]
        public IEnumerator Level07_ArrivalStair_HoldingRightClimbsFromTheTowerFloorToTheTopLanding()
        {
            yield return Load(Level07);
            SpiralStair stair = Object.FindAnyObjectByType<SpiralStair>();
            Assert.IsNotNull(stair, "The tower has its spiral stair.");
            float foot = stair.transform.position.y;

            // On the tower floor left of the foot, holding right walks onto the stair, round behind the column twice and up
            // onto the top landing. The stair steers the body (the collider), wherever it sits on the player's pivot.
            PlaceFeet(new Vector3(stair.transform.position.x - 2f, foot, 0f));
            yield return WaitReal(0.5f);
            float furthestBack = 0f;
            float highest = Feet.y;
            Press(keyboard.dKey);
            yield return WaitRealUntil(() =>
            {
                furthestBack = Mathf.Max(furthestBack, Feet.z);
                highest = Mathf.Max(highest, Feet.y);
                return !stair.Steering && Feet.y > stair.TopHeight - 0.2f && Feet.x > stair.transform.position.x;
            }, 15f);
            yield return ReleaseAll();
            yield return WaitReal(0.3f);
            Assert.Greater(furthestBack, 2.5f, $"The climb goes round behind the column. Highest {highest:F2}, feet at {Feet}, {stair.TurnsClimbed:F2} turns up");
            Assert.AreEqual(stair.TopHeight, Feet.y, 0.2f, $"Holding right climbs all the way to the top landing. Feet at {Feet}, {stair.TurnsClimbed:F2} turns up");
            Assert.Greater(Feet.x, stair.transform.position.x, $"And steps off onto the landing. Feet at {Feet}");
            Assert.AreEqual(0f, Feet.z, 0.05f, "Back on the route line.");
            Assert.IsFalse(stair.Steering, "The stair lets go at the top.");
        }

        //==================== LEVEL 7: THE FIELD OF FACES =====================
        // Puts the bottom of the player's collider at a point, wherever the collider sits on the player.
        private void PlaceFeet(Vector3 feet)
        {
            CharacterController body = player.GetComponent<CharacterController>();
            Teleport(feet + Vector3.up * (body.height * 0.5f + body.skinWidth) - body.center);
        }

        [UnityTest]
        public IEnumerator Level07_FieldOfFaces_FromThePlatform_DownTheTerraces_RunningRaisesNoGhosts_UpToTheDoorway()
        {
            yield return Load(Level07);
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            Assert.AreEqual(4, session.Sections.Count, "The bridge's three sections, then the Field of Faces: the level ends at its doorway.");
            Assert.AreEqual("Section 4 Field of Faces", session.Sections[3].name, "The Field of Faces is the checkpoint after the platform.");
            FaceFieldSteps steps = Object.FindAnyObjectByType<FaceFieldSteps>(FindObjectsInactive.Include);
            FaceFieldGhosts ghosts = Object.FindAnyObjectByType<FaceFieldGhosts>(FindObjectsInactive.Include);
            FieldOfFacesAudio chamberAudio = Object.FindAnyObjectByType<FieldOfFacesAudio>(FindObjectsInactive.Include);
            int smallPool = ghosts.SmallPoolSize;
            int largePool = ghosts.LargePoolSize;
            Assert.AreEqual(4, smallPool, "A small pool of small ghosts, made once.");
            Assert.AreEqual(0, largePool, "No large ghosts.");
            foreach (FaceGhost ghost in ghosts.All)
            {
                Assert.AreEqual(0, ghost.GetComponentsInChildren<Collider>(true).Length, $"'{ghost.name}' has nothing to collide with.");
            }

            PlaceFeet(new Vector3(84f, 12f, 0f));
            yield return WaitReal(0.5f);
            Assert.IsTrue(session.Sections[2].Area.Contains(Feet + Vector3.up), $"The run starts on the platform checkpoint. Feet at {Feet}");

            bool fogInside = false;
            float loudest = 0f;
            float widest = 0f;
            float nearestInChamber = float.PositiveInfinity;
            yield return HoldRun();
            float started = Time.realtimeSinceStartup;
            // The ending cutscene is switched off (11 Dec): the run ends on the last floor before the doorway.
            while (Time.realtimeSinceStartup - started < 45f && X < 318f && Feet.y > -5f)
            {
                if (X > 140f && X < 290f)
                {
                    fogInside |= RenderSettings.fog;
                    loudest = Mathf.Max(loudest, chamberAudio.Envelope);
                    if (X > 150f && X < 280f)
                    {
                        nearestInChamber = Mathf.Min(nearestInChamber, -Camera.main.transform.position.z);
                    }
                }

                if (X > 305f && X < 331f)
                {
                    widest = Mathf.Max(widest, -Camera.main.transform.position.z);
                }

                yield return null;
            }

            yield return ReleaseAll();
            Assert.GreaterOrEqual(X, 318f, $"Through the passage and down the terraces, the run reaches the last floor before the doorway. Feet at {Feet}");
            Assert.That(Feet.x, Is.InRange(314f, 328f), $"It takes over on the last floor before the doorway. Feet at {Feet}");
            Assert.Greater(Feet.y, 2.5f, $"On the floor, not under it. Feet at {Feet}");
            Assert.AreEqual(3, steps.HeavyLandings, "Each of the three drops is a heavy landing, measured from the real fall.");
            Assert.AreEqual(0, ghosts.LargeRisen, "Running off the drops is not a jump: no large ghost.");
            Assert.AreEqual(0, ghosts.SmallRisen, "Walking and running raise no ghosts: they come only with a landing from a jump.");
            Assert.Greater(nearestInChamber, 44f, $"Across the chamber the camera stands well back. Nearest {nearestInChamber:F1} m");
            Assert.LessOrEqual(ghosts.MostAtOnce, smallPool + largePool, "Never more ghosts than the pools hold.");
            Assert.AreEqual(smallPool, ghosts.SmallPoolSize, "The small pool never grows.");
            Assert.AreEqual(largePool, ghosts.LargePoolSize, "The large pool never grows.");
            Assert.IsTrue(fogInside, "The chamber stands in fog.");
            Assert.Greater(loudest, 0.99f, "The chamber's sound is fully in across the field.");
            Assert.Greater(widest, 50f, $"Near the doorway the view pulls far back: the protagonist is small. Camera {widest:F1} m away");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Level07_FieldOfFaces_DistantScreams_OnlyInTheChamber_NeverConstant()
        {
            yield return Load(Level07);
            FieldOfFacesAudio chamber = Object.FindAnyObjectByType<FieldOfFacesAudio>(FindObjectsInactive.Include);
            var voices = new List<AudioSource>();
            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (source.name.StartsWith("Under Floor Voices"))
                {
                    voices.Add(source);
                }
            }

            Assert.AreEqual(3, voices.Count, "Three places under the floor for the voices.");
            var samples = new float[1024];
            // How loud the voices reach the player: what each source plays, its volume and its distance.
            System.Func<float> heard = () =>
            {
                Vector3 ear = Object.FindAnyObjectByType<AudioListener>().transform.position;
                float sum = 0f;
                foreach (AudioSource voice in voices)
                {
                    voice.GetOutputData(samples, 0);
                    float square = 0f;
                    foreach (float sample in samples)
                    {
                        square += sample * sample;
                    }

                    float far = Mathf.InverseLerp(voice.maxDistance, voice.minDistance, Vector3.Distance(ear, voice.transform.position));
                    sum += Mathf.Sqrt(square / samples.Length) * Mathf.Lerp(1f, far, voice.spatialBlend);
                }

                return sum;
            };

            // On the bridge's platform, before the passage: nothing.
            PlaceFeet(new Vector3(84f, 12f, 0f));
            yield return WaitReal(1f);
            float outside = 0f;
            float until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until)
            {
                outside = Mathf.Max(outside, heard());
                yield return null;
            }

            Assert.AreEqual(0, chamber.VoicesPlayed, "No scream is started outside the chamber.");
            Assert.AreEqual(0, chamber.StepScreamsPlayed, "No step scream either.");
            FaceFieldSteps steps = Object.FindAnyObjectByType<FaceFieldSteps>(FindObjectsInactive.Include);
            FaceFieldSkulls faces = Object.FindAnyObjectByType<FaceFieldSkulls>(FindObjectsInactive.Include);
            Assert.AreEqual(0, faces.Waves, "And no faces.");
            Assert.Less(outside, 0.0001f, "And none is heard there.");

            // Standing still in the chamber: no footsteps, so no step screams.
            PlaceFeet(new Vector3(184f, 9f, 0f));
            yield return WaitReal(1.5f);
            int standing = chamber.StepScreamsPlayed;
            int stepsThen = steps.Steps;
            Vector3 stoodAt = Feet;
            yield return WaitReal(4f);
            Assert.AreEqual(standing, chamber.StepScreamsPlayed, $"Standing still, the floor is quiet. Feet {stoodAt} to {Feet}, {steps.Steps - stepsThen} steps, {Describe()}");

            foreach (bool running in new[] { true, false })
            {
                PlaceFeet(new Vector3(84f, 12f, 0f));
                yield return WaitReal(0.5f);
                int before = chamber.VoicesPlayed;
                int insideSteps = -1, insideScreams = 0, lastSteps = 0, lastScreams = 0, insideWaves = 0, lastWaves = 0;
                int screams = 0, frames = 0, sounding = 0, together = 0;
                float loudest = 0f, quietSince = Time.time;
                float camera = 0f;
                yield return HoldRun();
                if (!running)
                {
                    Release(keyboard.leftShiftKey);
                    yield return null;
                }

                float started = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - started < 70f && X < 302f && Feet.y > -5f)
                {
                    float now = heard();
                    int playing = 0;
                    foreach (AudioSource voice in voices)
                    {
                        playing += voice.isPlaying ? 1 : 0;
                    }

                    if (X > 124f && X < 298f)
                    {
                        if (insideSteps < 0)
                        {
                            insideSteps = steps.Steps;
                            insideScreams = chamber.StepScreamsPlayed;
                            insideWaves = faces.Waves;
                        }

                        lastSteps = steps.Steps;
                        lastScreams = chamber.StepScreamsPlayed;
                        lastWaves = faces.Waves;
                        frames++;
                        sounding += now > 0.003f ? 1 : 0;
                        together += playing > 1 ? 1 : 0;
                        loudest = Mathf.Max(loudest, now);
                        camera = Mathf.Max(camera, -Camera.main.transform.position.z);
                        if (now > 0.003f)
                        {
                            screams += Time.time - quietSince > 0.5f ? 1 : 0;
                            quietSince = Time.time;
                        }
                    }

                    yield return null;
                }

                yield return ReleaseAll();
                Debug.Log($"[Measure] L07 screams, {(running ? "running" : "walking")}: {chamber.VoicesPlayed - before} started, {screams} heard apart, sounding {100f * sounding / Mathf.Max(1, frames):F0} % of the chamber, two at once {100f * together / Mathf.Max(1, frames):F0} %, loudest {loudest:F3}, camera up to {camera:F0} m away, ends at {X:F0} after {Time.realtimeSinceStartup - started:F0} s");
                Debug.Log($"[Measure] L07 step screams, {(running ? "running" : "walking")}: {lastScreams - insideScreams} on {lastSteps - insideSteps} footsteps");
                Assert.GreaterOrEqual(X, 302f, "Through the chamber. The ending takes over further on.");
                Assert.Greater(lastSteps - insideSteps, 20, "The footsteps are counted.");
                Assert.AreEqual((lastSteps - insideSteps) / (float)faces.StepsPerWave, lastWaves - insideWaves, 1f, "A row of faces on every third footstep.");
                Assert.AreEqual(lastWaves - insideWaves, lastScreams - insideScreams, "Every row of faces has its scream, and no step scream comes without one.");
                Assert.GreaterOrEqual(screams, 1, "At least one scream is heard on the way.");
                Assert.Less(sounding, frames * 0.6f, "More silence than screams.");
            }

            // Back out of the chamber: whatever still plays cannot be heard.
            PlaceFeet(new Vector3(84f, 12f, 0f));
            yield return WaitReal(0.5f);
            float after = 0f;
            until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until)
            {
                after = Mathf.Max(after, heard());
                yield return null;
            }

            Assert.Less(after, 0.0001f, "Outside the chamber the screams are gone.");
        }

        [UnityTest]
        public IEnumerator Level07_FieldOfFaces_SmallGhostsRiseWhereAJumpLands_NoLargeOnes_NeverBlock_AndTheCheckpointClearsThem()
        {
            yield return Load(Level07);
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            RoomReset field = session.Sections[3];
            FaceFieldSteps steps = Object.FindAnyObjectByType<FaceFieldSteps>(FindObjectsInactive.Include);
            FaceFieldGhosts ghosts = Object.FindAnyObjectByType<FaceFieldGhosts>(FindObjectsInactive.Include);

            // Walking raises no ghost.
            PlaceFeet(new Vector3(184f, 9f, 0f));
            yield return WaitReal(0.8f);
            int small = ghosts.SmallRisen;
            int stepsBefore = steps.Steps;
            Press(keyboard.dKey);
            yield return WaitReal(1.5f);
            yield return ReleaseAll();
            yield return WaitReal(0.3f);
            Assert.Greater(steps.Steps, stepsBefore + 2, "Footsteps on the field are heard.");
            Assert.AreEqual(small, ghosts.SmallRisen, "Walking raises no ghost.");

            // An ordinary jump: nothing at the take-off, nothing in the air, one small ghost where it lands.
            int jumps = steps.Jumps;
            int landings = steps.Landings;
            int heavy = steps.HeavyLandings;
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => steps.Jumps > jumps, 1f);
            Assert.AreEqual(jumps + 1, steps.Jumps, "The jump is heard.");
            bool early = false;
            yield return WaitRealUntil(() =>
            {
                early |= steps.Landings == landings && ghosts.SmallRisen != small;
                return steps.Landings > landings;
            }, 3f);
            Assert.IsFalse(early, "No ghost at the take-off or in the air.");
            Assert.AreEqual(landings + 1, steps.Landings, $"The jump lands. Fall {player.LastFallHeight:F2}");
            Assert.AreEqual(small + 1, ghosts.SmallRisen, "The landing raises one small ghost.");
            Assert.AreEqual(heavy, steps.HeavyLandings, $"A jump on the flat is not heavy. Fall {player.LastFallHeight:F2}");
            FaceGhost risen = null;
            foreach (FaceGhost ghost in ghosts.All)
            {
                risen = ghost.IsShowing ? ghost : risen;
            }

            Assert.IsNotNull(risen, "The small ghost is showing.");
            Assert.AreEqual(0, risen.GetComponentsInChildren<Collider>(true).Length, "It has nothing to collide with.");
            yield return WaitReal(0.8f);
            Assert.AreEqual(small + 1, ghosts.SmallRisen, "Staying on the ground raises no more.");

            // Falling four and a half metres without a jump is a heavy landing, but raises nothing.
            PlaceFeet(new Vector3(192f, 9f + 4.5f, 0f));
            yield return WaitRealUntil(() => steps.HeavyLandings > heavy, 3f);
            Assert.AreEqual(heavy + 1, steps.HeavyLandings, $"The fall is a heavy landing. Fall {player.LastFallHeight:F2}");
            Assert.AreEqual(small + 1, ghosts.SmallRisen, "A fall without a jump raises no ghost.");

            // A jump down the drop to the next terrace: one small ghost at the heavy landing, and never a large one.
            yield return WaitReal(0.5f);
            PlaceFeet(new Vector3(221f, 9f, 0f));
            yield return WaitReal(0.8f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => X > 225.5f, 4f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => steps.HeavyLandings > heavy + 1, 4f);
            yield return ReleaseAll();
            Assert.AreEqual(heavy + 2, steps.HeavyLandings, $"The jump down the drop lands heavily. Fall {player.LastFallHeight:F2}, feet at {Feet}");
            Assert.AreEqual(small + 2, ghosts.SmallRisen, "The landing raises one small ghost.");
            Assert.AreEqual(0, ghosts.LargeRisen, "No large ghost, however heavy the landing.");

            // Walking on past it: nothing stops the player, nothing hurts.
            yield return WaitReal(0.6f);
            float before = X;
            Press(keyboard.dKey);
            yield return WaitReal(1.5f);
            yield return ReleaseAll();
            Assert.Greater(X, before + 2f, $"The player walks on. From {before} to {X}");
            Assert.IsFalse(FacilityUI.Current.IsReturning, "No return to a checkpoint: a ghost never harms.");
            yield return WaitRealUntil(() => ghosts.Showing == 0, risen.Duration + 2f);
            Assert.AreEqual(0, ghosts.Showing, "The ghosts fade and go by themselves.");

            // The checkpoint clears any ghost still rising and puts the player at the chamber's entrance.
            yield return WaitRealUntil(() => player.IsGrounded, 2f);
            yield return Tap(keyboard.wKey);
            yield return WaitRealUntil(() => ghosts.Showing > 0, 3f);
            Assert.Greater(ghosts.Showing, 0, "Another jump, another ghost.");
            field.ResetRoom();
            Assert.AreEqual(0, ghosts.Showing, "A reset clears the ghosts.");
            Assert.Less(Vector3.Distance(Feet, new Vector3(121f, 12f, 0f)), 0.2f, $"The reset returns the player to the chamber's entrance. Feet at {Feet}");
            yield return WaitReal(0.5f);
            Assert.AreEqual(0, ghosts.LargePoolSize, "Still no large ghosts.");
            Assert.Greater(Feet.y, 11.5f, $"And the player stays on the floor there. Feet at {Feet}");
        }

        [UnityTest]
        public IEnumerator Level07_FieldOfFaces_EveryThirdStepRaisesAWaveOfSkulls_JumpsMakeNoSmoke()
        {
            yield return Load(Level07);
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            FaceFieldSteps steps = Object.FindAnyObjectByType<FaceFieldSteps>(FindObjectsInactive.Include);
            FaceFieldSkulls skulls = Object.FindAnyObjectByType<FaceFieldSkulls>(FindObjectsInactive.Include);
            TraversalEffects effects = player.GetComponent<TraversalEffects>();
            Assert.IsNotNull(skulls, "The field has its step skulls.");
            Assert.AreEqual(3, skulls.StepsPerWave, "A wave on every third step (the user's Steps Per Wave since 11 Dec).");
            Assert.AreEqual("FOF_GhostSkull", skulls.Skulls.GetComponent<ParticleSystemRenderer>().sharedMaterial.mainTexture.name, "The particles are skulls.");
            Assert.AreEqual(2, skulls.QuietOnField.Count, "The player's jump and landing dust are kept quiet on the field.");
            Assert.IsFalse(GameObject.Find("Jump Burst"), "The field's own landing burst is gone.");

            // Off the field (on the platform) the player's own dust shows as everywhere else.
            PlaceFeet(new Vector3(84f, 12f, 0f));
            yield return WaitReal(0.5f);
            Assert.IsFalse(skulls.PlayerDustQuiet, "Off the field the player's dust is left alone.");
            foreach (ParticleSystem dust in skulls.QuietOnField)
            {
                Assert.IsTrue(dust.GetComponent<ParticleSystemRenderer>().enabled, $"'{dust.name}' shows off the field.");
            }

            // Walking along the walkway: a wave on every third footstep, never on the others, low over the floor.
            float floor = 9f;
            float highest = 0f;
            float lowest = float.PositiveInfinity;
            var particles = new ParticleSystem.Particle[skulls.Skulls.main.maxParticles];
            PlaceFeet(new Vector3(186f, floor, 0f));
            yield return WaitReal(0.8f);
            Assert.IsTrue(skulls.PlayerDustQuiet, "On the field the player's dust is kept quiet.");
            int stepsBefore = skulls.StepsCounted;
            int wavesBefore = skulls.Waves;
            Press(keyboard.dKey);
            float started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 2.5f)
            {
                int n = skulls.Skulls.GetParticles(particles);
                for (int i = 0; i < n; i++)
                {
                    highest = Mathf.Max(highest, particles[i].position.y - floor);
                    lowest = Mathf.Min(lowest, particles[i].position.y - floor);
                }

                yield return null;
            }

            yield return ReleaseAll();
            yield return WaitReal(0.5f);
            int walked = skulls.StepsCounted - stepsBefore;
            Assert.GreaterOrEqual(walked, 4, $"Footsteps on the field are heard. Steps {walked}");
            Assert.AreEqual(steps.Steps, skulls.StepsCounted, "Every footstep on the field is counted.");
            int perWave = skulls.StepsPerWave;
            Assert.AreEqual((skulls.StepsCounted + perWave - 1) / perWave - (stepsBefore + perWave - 1) / perWave, skulls.Waves - wavesBefore, $"One wave with the first step and one for every {perWave} after it. Steps {walked}, waves {skulls.Waves - wavesBefore}");
            Assert.GreaterOrEqual(skulls.LastWaveSkulls, 3, "A wave is a row of skulls.");
            Assert.Greater(highest, 0f, "The skulls are seen.");
            Assert.Greater(lowest, 0f, $"They rise from the floor, not under it. Lowest {lowest:F2}");
            Assert.Less(highest, 4f, $"They stay within about 4 m of the floor (the user's 11 Dec settings: lift 0.46, wave height 0.79, rise 0.61 to 1.19 m/s). Highest {highest:F2}");
            float waveLow = float.PositiveInfinity;
            float waveHigh = float.NegativeInfinity;
            for (float x = 186f; x < 190f; x += 0.1f)
            {
                waveLow = Mathf.Min(waveLow, skulls.WaveAt(x));
                waveHigh = Mathf.Max(waveHigh, skulls.WaveAt(x));
            }

            Assert.Greater(waveHigh - waveLow, 0.15f, $"Their heights follow a wave along the floor. Low {waveLow:F2}, high {waveHigh:F2}");
            Assert.Greater(waveLow, 0f, "The wave never dips under the floor.");
            Assert.LessOrEqual(skulls.Skulls.particleCount, skulls.Skulls.main.maxParticles, "They never grow past their limit.");

            // A standing jump: no skulls, no smoke shown, from the field or from the player.
            yield return WaitReal(2f);
            int waves = skulls.Waves;
            int jumpBursts = effects.JumpBursts;
            int landings = steps.Landings;
            yield return Tap(keyboard.wKey);
            yield return WaitReal(0.1f);
            foreach (ParticleSystem dust in skulls.QuietOnField)
            {
                Assert.IsFalse(dust.GetComponent<ParticleSystemRenderer>().enabled, $"'{dust.name}' is not shown on the field.");
            }

            yield return WaitRealUntil(() => steps.Landings > landings, 3f);
            Assert.AreEqual(landings + 1, steps.Landings, "The jump lands.");
            Assert.AreEqual(jumpBursts + 1, effects.JumpBursts, "The player's own effects still run as always; they are only not shown here.");
            Assert.AreEqual(waves, skulls.Waves, "A jump raises no skulls.");

            // Leaving the field shows the player's dust again, cleared.
            PlaceFeet(new Vector3(84f, 12f, 0f));
            yield return WaitReal(0.5f);
            Assert.IsFalse(skulls.PlayerDustQuiet, "Off the field again, the player's dust shows.");
            foreach (ParticleSystem dust in skulls.QuietOnField)
            {
                Assert.IsTrue(dust.GetComponent<ParticleSystemRenderer>().enabled, $"'{dust.name}' shows again.");
            }

            // The checkpoint clears the skulls and starts counting again.
            PlaceFeet(new Vector3(186f, floor, 0f));
            yield return WaitReal(0.3f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => skulls.Skulls.particleCount > 0, 3f);
            yield return ReleaseAll();
            session.Sections[3].ResetRoom();
            Assert.AreEqual(0, skulls.Skulls.particleCount, "A reset clears the skulls.");
            Assert.AreEqual(0, skulls.PendingSkulls, "And any still to come.");
            Assert.AreEqual(0, skulls.StepsCounted, "And starts counting steps again.");
        }

        // What the player sees and hears of a face begins in the same frame, with the very first step on the field, every time.
        [UnityTest]
        public IEnumerator Level07_FieldOfFaces_TheFirstStepRaisesTheFaces_AndTheScreamStartsInTheSameFrame()
        {
            yield return Load(Level07);
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            FaceFieldSkulls skulls = Object.FindAnyObjectByType<FaceFieldSkulls>(FindObjectsInactive.Include);
            FieldOfFacesAudio chamber = Object.FindAnyObjectByType<FieldOfFacesAudio>(FindObjectsInactive.Include);
            FaceFieldSteps steps = Object.FindAnyObjectByType<FaceFieldSteps>(FindObjectsInactive.Include);
            Gradient fade = skulls.Skulls.colorOverLifetime.color.gradient;
            float life = skulls.Skulls.main.startLifetime.constantMax;
            Assert.GreaterOrEqual(fade.Evaluate(0.1f / life).a, 0.95f, "A face is fully there a tenth of a second after it appears.");
            int rows = 0;
            System.Action<Vector3> seen = feet =>
            {
                rows++;
                Assert.Greater(skulls.Skulls.particleCount, 0, "The first faces of the row are out in this frame.");
                Assert.AreEqual(skulls.Waves, rows, "Counted.");
            };
            skulls.Waved += seen;
            foreach (bool running in new[] { false, true })
            {
                session.Sections[3].ResetRoom();
                PlaceFeet(new Vector3(steps.FromX - 3f, 12f, 0f));
                yield return null;
                int stepsBefore = steps.Steps, screamsBefore = chamber.StepScreamsPlayed, voicesBefore = chamber.VoicesPlayed, rowsBefore = rows;
                yield return WaitReal(0.6f);
                Press(keyboard.dKey);
                if (running)
                {
                    // A frame apart: two keys pressed in one frame leave only the second one held.
                    yield return null;
                    Press(keyboard.leftShiftKey);
                }

                yield return WaitRealUntil(() => steps.Steps > stepsBefore, 4f);
                Assert.AreEqual(stepsBefore + 1, steps.Steps, "The first step on the field.");
                Assert.AreEqual(rowsBefore + 1, rows, "Raises the first faces.");
                Assert.AreEqual(screamsBefore + 1, chamber.StepScreamsPlayed, "And their scream has started in the same frame.");
                Assert.AreEqual(voicesBefore, chamber.VoicesPlayed, "Nothing else has screamed before them, not after a return to the checkpoint either.");
                Assert.AreEqual(running, player.IsRunning, "Walking the first time, running the second.");
                yield return WaitReal(0.1f);
                Assert.AreEqual(0, skulls.PendingSkulls, "The whole row is out a tenth of a second after the step.");
                Assert.AreEqual(skulls.LastWaveSkulls, skulls.Skulls.particleCount, "And all of it shows.");
                float until = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < until)
                {
                    Assert.AreEqual(rows - rowsBefore, chamber.StepScreamsPlayed - screamsBefore, "Every row of faces has its scream, in the same frame.");
                    yield return null;
                }

                yield return ReleaseAll();
                Assert.Greater(rows - rowsBefore, 1, "And it goes on like that.");
                yield return WaitReal(0.5f);
            }

            skulls.Waved -= seen;
        }

        //==================== LEVEL 7: THE EXIT INTO DAYLIGHT =====================
        // Switched off on 11 Dec, switched back on 12 Dec as the way into L08's Final Reveal.
        [UnityTest, Timeout(120000)]
        public IEnumerator Level07_TheEnd_TheShutterRisesByItself_DaylightComesIn_TheProtagonistWalksOut_AsTheCameraPullsBack()
        {
            yield return Load(Level07);
            ExitIntoDaylight ending = Object.FindAnyObjectByType<ExitIntoDaylight>(FindObjectsInactive.Include);
            Assert.NotNull(ending, "Level 7 ends at the Field of Faces doorway.");
            AccessDoor door = ending.Door;
            LevelExit exit = Object.FindAnyObjectByType<LevelExit>(FindObjectsInactive.Include);
            PlaytestSession session = Object.FindAnyObjectByType<PlaytestSession>(FindObjectsInactive.Include);
            FieldOfFacesAudio chamberAudio = Object.FindAnyObjectByType<FieldOfFacesAudio>(FindObjectsInactive.Include);
            Animator animator = player.GetComponentInChildren<Animator>();
            Camera view = Camera.main;
            foreach (string room in new[] { "Room 3 Shaft", "Room 4 Collapse Run", "Room 5 Maintenance Opening" })
            {
                GameObject off = FindNamed(room);
                Assert.IsTrue(off == null || !off.activeInHierarchy, $"'{room}' is switched off: nothing comes after the doorway.");
            }

            Assert.AreEqual("L08_Exterior", exit.NextScene, "The way out leads on to the exterior.");
            Assert.IsFalse(exit.BrightTransition, "Through the dark transition: it is night outside.");
            Assert.Greater(exit.transform.position.x, ending.StopAt.position.x + 10f, "The exit is outside, past the doorway.");
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The shutter is down.");

            // Running up to the doorway: the ending takes over, the shutter rises and the light comes with it.
            PlaceFeet(new Vector3(300f, 3f, 0f));
            yield return WaitReal(1f);
            Assert.AreEqual(0f, ending.Daylight, 0.001f, "While the shutter is down there is no daylight.");
            yield return HoldRun();
            yield return WaitRealUntil(() => ending.Played, 8f);
            yield return ReleaseAll();
            Assert.IsTrue(ending.Played, $"Running up to the doorway starts the ending. Feet at {Feet}");
            Assert.IsTrue(FacilityUI.Current.IsCutscene && !player.enabled, "Control is taken, as in the other cutscenes.");
            yield return WaitRealUntil(() => ending.Stage == "Watching", 6f);
            Assert.AreEqual("Watching", ending.Stage);
            Assert.AreEqual(ending.StopAt.position.x, X, 0.1f, "Even from a run, the protagonist slows to a stop at the same place.");
            Assert.AreNotEqual(AccessDoor.DoorState.Closed, door.State, "The shutter rises by itself.");
            float lightThen = ending.Daylight;
            yield return WaitReal(0.5f);
            Assert.Greater(ending.Daylight, lightThen, "The daylight comes in as the shutter rises.");

            // A restart of the section during the ending puts all of it back.
            session.Sections[3].ResetRoom();
            yield return null;
            Assert.AreEqual("Waiting", ending.Stage, "A reset puts the ending back.");
            Assert.AreEqual(AccessDoor.DoorState.Closed, door.State, "The shutter is down again.");
            Assert.AreEqual(0f, ending.Daylight, 0.001f, "The light is out again.");
            Assert.IsTrue(player.enabled && !FacilityUI.Current.IsCutscene, "Control is back.");
            Assert.IsFalse(ending.ExitCamera.enabled, "The gameplay camera is back.");

            // Walking up this time: the whole ending, to the level's exit.
            PlaceFeet(new Vector3(305f, 3f, 0f));
            yield return WaitReal(1f);
            Quaternion angle = view.transform.rotation;
            float fov = view.fieldOfView;
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => ending.Played, 10f);
            yield return ReleaseAll();
            Assert.IsTrue(ending.Played, $"Walking up starts it too. Feet at {Feet}");
            float doorWhenWalking = -1f;
            float lowest = float.PositiveInfinity;
            float highest = float.NegativeInfinity;
            float fastest = 0f;
            float lastZ = view.transform.position.z;
            bool cameCloser = false;
            bool turned = false;
            yield return WaitRealUntil(() =>
            {
                if (ending.Stage == "Walking Out" || ending.Stage == "Outside")
                {
                    if (doorWhenWalking < 0f)
                    {
                        doorWhenWalking = ending.DoorOpen;
                    }

                    lowest = Mathf.Min(lowest, Feet.y);
                    highest = Mathf.Max(highest, Feet.y);
                    fastest = Mathf.Max(fastest, animator.GetFloat("Speed"));
                }

                float z = view.transform.position.z;
                cameCloser |= ending.Pulled > 0f && z > lastZ + 0.01f;
                lastZ = z;
                turned |= Quaternion.Angle(angle, view.transform.rotation) > 0.01f || Mathf.Abs(view.fieldOfView - fov) > 0.01f;
                return ending.Finished;
            }, 45f);
            Assert.IsTrue(ending.Finished, $"The ending plays through. Stage {ending.Stage}, feet at {Feet}");
            Assert.AreEqual(ending.WalkTo.position.x, X, 0.1f, "The protagonist walks out into the light and stops.");
            Assert.GreaterOrEqual(doorWhenWalking, 0.5f, "They walk only once the shutter is well up.");
            Assert.AreEqual(1f, ending.DoorOpen, 0.001f, "The shutter is fully up.");
            Assert.AreEqual(1f, ending.Daylight, 0.001f, "The daylight is fully in.");
            Assert.GreaterOrEqual(door.MovementSoundsPlayed, 1, "The shutter sounds as it rises.");
            Assert.That(fastest, Is.InRange(1.4f, 1.7f), "They walk out at the walk clip's own pace.");
            Assert.Less(highest - lowest, 0.05f, $"The feet stay on the floor all the way out: no float, no drop. {lowest:F3} to {highest:F3}");
            Assert.AreEqual(ending.PullBack, ending.Pulled, 0.05f, "The camera has pulled back the whole way.");
            Assert.IsFalse(cameCloser, "The pull back only ever moves away.");
            Assert.IsFalse(turned, "The camera never turns or zooms: it stays side-on.");
            Assert.AreEqual(0f, chamberAudio.Envelope, 0.01f, "The chamber's sound has faded behind them.");
            yield return WaitRealUntil(() => exit.Used, 3f);
            Assert.IsTrue(exit.Used, "Then the level ends through its exit.");
        }

        //==================== LEVEL 7: THE SKULL CHAMBER MUSIC =====================
        private const string L07ChamberMusic = "L07 Chamber Music (the skull chamber, from its entrance to the exit doorway)";

        [UnityTest, Timeout(120000)]
        public IEnumerator Level07_Music_TheChaseFromTheStart_ThenAtTheUpperPlatformTheChamberMusic_NeverBothAtOnce_AndItFadesBeforeTheExitDoorway()
        {
            yield return Load(Level07);
            GameObject root = FindNamed(L07ChamberMusic);
            Assert.NotNull(root, "The skull chamber has its own music.");
            LevelMusic chamber = root.GetComponent<LevelMusic>();
            LevelMusic chase = FindNamed(L07Music).GetComponent<LevelMusic>();
            AudioSource loop = root.GetComponent<AudioSource>();
            AudioChannel intro = root.transform.Find("Intro (plays once, then the loop)").GetComponent<AudioChannel>();
            Assert.AreEqual("MUS_L07_Chamber_Loop", loop.clip.name, "It loops the chamber track.");
            Assert.AreEqual("MUS_L07_Chamber_Intro", intro.Source.clip.name, "After its own opening.");
            Assert.IsTrue(chase.IsPlaying, "The trailer and chase music plays from the start of the level.");
            Assert.IsFalse(chamber.IsAudible, "None of the chamber music before the bridge is crossed.");

            // Up on the platform after the bridge: the chase fades and the chamber music follows at once, never over it.
            Teleport(new Vector3(83f, 16.5f, 0f));
            bool both = false;
            float chaseGone = -1f, chamberFrom = -1f, start = Time.realtimeSinceStartup;
            yield return WaitRealUntil(() =>
            {
                both |= chase.IsAudible && chamber.IsAudible;
                chaseGone = chaseGone < 0f && !chase.IsAudible ? Time.realtimeSinceStartup : chaseGone;
                chamberFrom = chamberFrom < 0f && chamber.IsAudible ? Time.realtimeSinceStartup : chamberFrom;
                return chamberFrom > 0f && Time.realtimeSinceStartup > chamberFrom + 1f;
            }, 10f);
            Assert.IsFalse(both, "The two are never heard together.");
            Assert.IsFalse(chase.IsPlaying, "The chase music fades out after the bridge.");
            Assert.Greater(chaseGone, 0f, "And is gone.");
            Assert.Less(chaseGone - start, 3.5f, $"Quickly: {chaseGone - start:F1} s.");
            Assert.Less(chamberFrom - chaseGone, 0.2f, $"The chamber music starts as soon as it is gone: {chamberFrom - chaseGone:F2} s later.");
            Assert.IsTrue(intro.Source.isPlaying, "From its opening.");

            // Into the chamber (or a restart in it): it carries on, it does not start again.
            float introTime = intro.Source.time;
            Teleport(new Vector3(122f, 16f, 0f));
            yield return WaitReal(1f);
            Assert.IsTrue(chamber.IsPlaying && intro.Source.time > introTime, "It carries on into the chamber.");

            // Up to the doorway: it fades out before the way out.
            Teleport(new Vector3(312.5f, 4.2f, 0f));
            yield return WaitRealUntil(() => !chamber.IsPlaying, 3f);
            Assert.IsFalse(chamber.IsPlaying, "Nearing the exit doorway fades it out.");
            yield return WaitRealUntil(() => chamber.State == "Stopped", 10f);
            Assert.AreEqual("Stopped", chamber.State, "And then it stops.");
            Assert.IsFalse(intro.Source.isPlaying || loop.isPlaying, "Nothing of it is left playing.");
        }

        //==================== LEVEL MUSIC, LEVELS 0 TO 5 =====================

        // The level music heard right now (the last one found), and how many are heard at once.
        private static LevelMusic AudibleMusic(out int count)
        {
            LevelMusic heard = null;
            count = 0;
            foreach (LevelMusic m in Object.FindObjectsByType<LevelMusic>(FindObjectsSortMode.None))
            {
                if (m.IsAudible)
                {
                    heard = m;
                    count++;
                }
            }

            return heard;
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator LevelMusic_Levels00To05_EachPlaysItsOwnTrackFromTheStart_FadesOnTheWayOut_AndTwoAreNeverHeardTogether()
        {
            string[] levels = { Level00, Level02, Level03, LevelGallery, LevelAnnex };
            string[] tracks = { "MUS_L00_Opening", "MUS_L02_Transport", "MUS_L03_Observation", "MUS_L04_Gallery", "MUS_L05_Annex" };
            string[] endings = { "The Run", "Intake Walk (ending)", "Hole Jump (to the Containment Wing)", "Gallery Walk (ending)", "Annex Walk (ending)" };
            string[] next = { Level01, Level03, LevelGallery, LevelAnnex, Level06 };
            for (int i = 0; i < levels.Length; i++)
            {
                if (i == 0)
                {
                    GameProgress.Clear();
                    yield return LoadOpeningPastTheAwakening();
                }
                else
                {
                    yield return Load(levels[i]);
                }

                LevelMusic music = null;
                int heardAtOnce = 0;
                yield return WaitRealUntil(() => (music = AudibleMusic(out heardAtOnce)) != null, 3f);
                Assert.NotNull(music, $"{levels[i]}: its music starts with the level.");
                Assert.AreEqual(1, heardAtOnce, $"{levels[i]}: and it is the only music.");
                Assert.AreEqual(tracks[i] + "_Loop", music.GetComponent<AudioSource>().clip.name, $"{levels[i]}: its own track.");
                AudioSource intro = music.transform.Find("Intro (plays once, then the loop)").GetComponent<AudioSource>();
                Assert.AreEqual(tracks[i] + "_Intro", intro.clip.name, $"{levels[i]}: after its own opening.");
                Assert.IsTrue(intro.isPlaying, $"{levels[i]}: which plays first.");
                yield return WaitReal(2f);
                Assert.IsTrue(music.IsPlaying && music.IsAudible, $"{levels[i]}: it keeps playing.");

                // Into the level's own ending: the music fades on the way out, before the next level loads.
                Collider way = FindNamed(endings[i]).GetComponent<Collider>();
                if (i == 0)
                {
                    // As in the run's own test: a few metres before the trigger, walking in.
                    Teleport(new Vector3(way.transform.position.x - 6f, 1f, 0f));
                    yield return WaitReal(0.4f);
                }
                else if (i == 3)
                {
                    // As in the Gallery's ending test: after the landing, up to the sealed door, which opens itself.
                    yield return WaitForTheLanding();
                    Vector3 door = Object.FindAnyObjectByType<DoorOpensItself>(FindObjectsInactive.Include).transform.position;
                    yield return StandAt(door.x - 4f, door.y - 2f);
                }
                else if (i == 4)
                {
                    // As in the Annex's way out test.
                    yield return StandAt(224f, 15f);
                }
                else
                {
                    float floor = i == 2 ? 14f : way.bounds.min.y;
                    TeleportToFeet(new Vector3(i == 2 ? 290f : way.bounds.center.x, floor + 0.05f, 0f));
                }

                Press(keyboard.dKey);
                int most = 0;
                float silentAt = -1f, changedAt = -1f;
                yield return WaitRealUntil(() =>
                {
                    AudibleMusic(out int n);
                    most = Mathf.Max(most, n);
                    if (silentAt < 0f && music != null && !music.IsAudible)
                    {
                        silentAt = Time.realtimeSinceStartup;
                    }

                    if (SceneManager.GetActiveScene().name == next[i])
                    {
                        changedAt = Time.realtimeSinceStartup;
                        return true;
                    }

                    return false;
                }, 40f);
                Release(keyboard.dKey);
                Assert.AreEqual(next[i], SceneManager.GetActiveScene().name, $"{levels[i]}: its way out leads on.");
                Assert.Greater(silentAt, 0f, $"{levels[i]}: its music has gone quiet before the next level.");
                Assert.Less(silentAt, changedAt, $"{levels[i]}: before the next level, {changedAt - silentAt:F1} s.");
                Debug.Log($"[Measure] {levels[i]} music silent {changedAt - silentAt:F1} s before {next[i]} loads");

                // The next level: its own music comes in by itself, never over another.
                yield return WaitRealUntil(() =>
                {
                    AudibleMusic(out int n);
                    most = Mathf.Max(most, n);
                    return false;
                }, 4f);
                Assert.LessOrEqual(most, 1, $"{levels[i]} to {next[i]}: two pieces of music are never heard together.");
                LevelMusic then = AudibleMusic(out _);
                if (i + 1 < levels.Length && next[i] == levels[i + 1])
                {
                    Assert.NotNull(then, $"{next[i]}: its music starts on arrival.");
                    Assert.AreEqual(tracks[i + 1] + "_Loop", then.GetComponent<AudioSource>().clip.name, $"{next[i]}: its own track.");
                }
                else if (next[i] == Level06)
                {
                    // Since 21 Dec the Central Core has its own quiet music.
                    Assert.NotNull(then, "The Central Core's own quiet music starts on arrival.");
                    Assert.AreEqual("MUS_L06_Core_Loop", then.GetComponent<AudioSource>().clip.name, "The Central Core: its own track.");
                }
            }
        }

        //==================== LEVEL 8 =====================
        [UnityTest]
        [Ignore("The Drone Strike is switched off on 12 Dec: L08 now ends with the Final Reveal (the test below).")]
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

        //==================== LEVEL 8: THE FINAL REVEAL =====================
        [UnityTest, Timeout(180000)]
        public IEnumerator Level08_FinalReveal_TheyWalkToTheEndThemselves_TheFootingGivesWayWithoutAPause_AHandCatchesTheirs_InSilence_ThenTheTitleAlone_ThenTheMainMenu()
        {
            yield return Load(Level08);
            GameObject reveal = FindNamed("Final Reveal (L08: the fall, the hand, the title)");
            Assert.NotNull(reveal, "L08 ends with the Final Reveal.");
            var director = reveal.GetComponent<UnityEngine.Playables.PlayableDirector>();
            GameObject stand = FindNamed("Protagonist Double (timeline only)");
            GameObject hand = FindNamed("Flytrap Hand (the catch; from its own model, nothing else of it)");
            Transform walkwayEnd = FindNamed("Walkway End (gives way, moved by the Final Reveal timeline)").transform;
            AudioSource wind = FindNamed("Wind (outside; switched off at the catch by the Final Reveal timeline)").GetComponent<AudioSource>();
            AudioSource impact = FindNamed("Impact Sound (the cut to black)").GetComponent<AudioSource>();
            EndingSequence ending = Object.FindAnyObjectByType<EndingSequence>(FindObjectsInactive.Include);
            FacilityUI ui = FacilityUI.Current;
            foreach (string off in new[] { "Drone Strike", "Drone", "CM Ending View", "Ending Music" })
            {
                GameObject old = FindNamed(off);
                Assert.IsTrue(old == null || !old.activeInHierarchy, $"The old ending's '{off}' is switched off: no enemy, nothing to fight.");
            }

            // The hand is the figure's own: its forearm and hand alone, in its own material, nothing else of it.
            Renderer[] handParts = hand.GetComponentsInChildren<Renderer>(true);
            Assert.AreEqual(1, handParts.Length, "The catching hand is one mesh: no body, no face.");
            Assert.AreEqual("VenusFlyTrap_RightHand", handParts[0].GetComponent<MeshFilter>().sharedMesh.name, "Cut from the figure's own model.");
            Assert.AreEqual("New Material 1", handParts[0].sharedMaterial.name, "In the figure's own material.");

            Assert.AreNotEqual(UnityEngine.Playables.PlayState.Playing, director.state, "Nothing plays on the way along the walkway.");
            Assert.IsFalse(stand.activeInHierarchy || hand.activeInHierarchy, "The stand-in and the hand wait, hidden.");
            Assert.IsTrue(wind.isPlaying, "Outside, the wind.");

            // Walking to the end of the walkway: control is taken some fourteen metres before the edge.
            Teleport(new Vector3(112f, 1.0f, 0f));
            yield return WaitReal(0.4f);
            Press(keyboard.dKey);
            yield return WaitRealUntil(() => director.state == UnityEngine.Playables.PlayState.Playing, 8f);
            float takenAt = X;
            yield return ReleaseAll();
            Assert.AreEqual(UnityEngine.Playables.PlayState.Playing, director.state, $"Walking on starts the Final Reveal. At {player.transform.position}");
            Assert.That(130f - takenAt, Is.InRange(11f, 15f), $"Control is taken about fourteen metres before the edge: at x {takenAt:F1}.");
            Assert.IsTrue(ui.IsCutscene, "As a cutscene.");
            Assert.IsTrue(player.gameObject.activeInHierarchy && player.enabled, "The protagonist walks on themselves: no stand-in for the walk.");
            Assert.IsFalse(stand.activeInHierarchy, "The stand-in waits, hidden.");
            string savedScene = GameProgress.Scene;
            int savedRoom = GameProgress.Room;
            PlayerSounds steps = player.GetComponentInChildren<PlayerSounds>();
            int stepsAtTakeover = steps.StepsPlayed;
            float footingAt = -1f, standInAt = -1f, hiddenAt = -1f, lastMovedAt = -1f, xAtFooting = 0f, slowest = float.MaxValue;
            float lastX = X, windowStart = 0f, windowX = X;
            Animator walker = player.GetComponentInChildren<Animator>();
            Transform leftToes = walker.GetBoneTransform(HumanBodyBones.LeftToes), rightToes = walker.GetBoneTransform(HumanBodyBones.RightToes), hips = walker.GetBoneTransform(HumanBodyBones.Hips);
            float lastPace = player.Velocity.x, hardestBrake = 0f, lowestToes = float.MaxValue, lowestHips = float.MaxValue;
            bool failed = false;

            var cameras = new List<string>();
            bool handEarly = false;
            bool fell = false;
            bool windAfterCatch = false;
            bool impactHeard = false;
            double darkAt = -1.0;
            var sounds = new HashSet<string>();
            float loudestWhileHolding = 0f;
            float loudestAtImpact = 0f;
            var output = new float[1024];
            yield return WaitRealUntil(() =>
            {
                double t = director.time;
                string live = ActiveCamera();
                if (live != null && (cameras.Count == 0 || cameras[cameras.Count - 1] != live))
                {
                    cameras.Add(live);
                }

                handEarly |= t < 10.95 && hand.activeInHierarchy;
                fell |= t > 7.0 && walkwayEnd.position.y < -1f;
                failed |= ui.IsReturning || ui.MessageText == "CONTAINED";

                // The walk: the real protagonist, never standing still before the footing goes.
                if (player.gameObject.activeInHierarchy)
                {
                    if (X - lastX > 0.002f)
                    {
                        lastMovedAt = (float)t;
                    }

                    lastX = X;
                    if (footingAt < 0f)
                    {
                        hardestBrake = Mathf.Max(hardestBrake, lastPace - player.Velocity.x);
                        lastPace = player.Velocity.x;
                        if (t > 1.3 && t < 5.9)
                        {
                            lowestToes = Mathf.Min(lowestToes, Mathf.Min(leftToes.position.y, rightToes.position.y));
                            lowestHips = Mathf.Min(lowestHips, hips.position.y);
                        }
                    }

                    if (footingAt < 0f && t - windowStart >= 0.5f)
                    {
                        if (t > 0.6)
                        {
                            slowest = Mathf.Min(slowest, (X - windowX) / (float)(t - windowStart));
                        }

                        windowStart = (float)t;
                        windowX = X;
                    }
                }
                else if (hiddenAt < 0f)
                {
                    hiddenAt = (float)t;
                }

                if (footingAt < 0f && (walkwayEnd.position.y < -0.01f || Mathf.Abs(Mathf.DeltaAngle(0f, walkwayEnd.eulerAngles.z)) > 0.3f))
                {
                    footingAt = (float)t;
                    xAtFooting = X;
                }

                if (standInAt < 0f && stand.activeInHierarchy)
                {
                    standInAt = (float)t;
                }

                windAfterCatch |= t > 11.05 && wind.isActiveAndEnabled && wind.isPlaying;

                // What the listener actually outputs: Timeline starts an audio clip's source a moment early, on the audio
                // clock, so a source can report playing before its clip is heard.
                AudioListener.GetOutputData(output, 0);
                float peak = 0f;
                foreach (float sample in output)
                {
                    peak = Mathf.Max(peak, Mathf.Abs(sample));
                }

                if (t > 11.1 && t < 14.9)
                {
                    loudestWhileHolding = Mathf.Max(loudestWhileHolding, peak);
                    foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                    {
                        if (source.isPlaying && source != impact)
                        {
                            sounds.Add(source.name);
                        }
                    }
                }

                if (t >= 15.0)
                {
                    impactHeard |= impact.isPlaying;
                    loudestAtImpact = Mathf.Max(loudestAtImpact, peak);
                }

                if (darkAt < 0.0 && ui.Darkness > 0.99f)
                {
                    darkAt = t;
                }

                return t >= 15.4;
            }, 25f);

            Debug.Log($"[L08 reveal] taken at x {takenAt:F2}; hardest braking in one frame {hardestBrake:F2} m/s; toes down to {lowestToes:F3}, hips down to {lowestHips:F3} m; slowest walk {slowest:F2} m/s; last moved {lastMovedAt:F2} s; footing goes {footingAt:F2} s at x {xAtFooting:F2}; stand-in {standInAt:F2} s; hidden {hiddenAt:F2} s; steps {steps.StepsPlayed - stepsAtTakeover}");
            Assert.Greater(slowest, 1.2f, $"They walk on at a steady pace, without stopping: slowest {slowest:F2} m/s.");
            Assert.Less(slowest, 2.2f, $"A walk, not a run: {slowest:F2} m/s.");
            // Before 25 Dec the run braked to the walk in one frame (4.4 m/s), and the imported walk clip dipped the body on
            // every second step (hips down to 0.86 m, toes 4 cm into the deck), which read as step, pause, step.
            Assert.Less(hardestBrake, 2f, $"The run eases into the walk instead of braking at once: {hardestBrake:F2} m/s in one frame.");
            Assert.Greater(lowestToes, -0.02f, $"The feet walk on the deck, not in it: toes down to {lowestToes:F3} m.");
            Assert.Greater(lowestHips, 0.88f, $"An even walk, without a dip on every second step: hips down to {lowestHips:F3} m.");
            Assert.Greater(steps.StepsPlayed - stepsAtTakeover, 4, "Their own footsteps are heard on the walk to the end.");
            Assert.That(xAtFooting, Is.InRange(124.8f, 129.5f), "The footing goes while they stand on the last section.");
            Assert.GreaterOrEqual(lastMovedAt, footingAt - 0.05f, $"No pause at the edge: still walking when the footing goes (last moved {lastMovedAt:F2} s, footing {footingAt:F2} s).");
            Assert.GreaterOrEqual(standInAt, footingAt, "The stand-in appears only once the footing has gone.");
            Assert.AreEqual(standInAt, hiddenAt, 0.05f, "The stand-in takes over on the same frame the protagonist is hidden, at the cut.");
            Assert.Less(standInAt - footingAt, 0.5f, $"The cut comes straight after the footing goes: {standInAt - footingAt:F2} s.");
            Assert.IsFalse(failed, "Falling here is the ending, not a failure: no restart, no CONTAINED.");
            Assert.AreEqual(savedScene, GameProgress.Scene, "No checkpoint is recorded during the fall.");
            Assert.AreEqual(savedRoom, GameProgress.Room, "The saved room is still the walkway.");

            string order = string.Join(" > ", cameras);
            Assert.That(cameras, Is.SupersetOf(new[] { "CM Edge (the walk to the end)", "CM Fall (follows them down)", "CM Hands (the close-up, a slow push in)" }), $"The edge, the fall, the hands: {order}");
            Assert.AreEqual("CM Hands (the close-up, a slow push in)", cameras[cameras.Count - 1], $"It ends on the hands. {order}");
            Assert.IsTrue(fell, "The end of the walkway gives way under them.");
            Assert.IsFalse(handEarly, "The hand appears only at the catch.");
            Assert.IsTrue(hand.activeInHierarchy, "Then it holds on.");
            Assert.IsFalse(windAfterCatch, "The wind goes with the catch.");
            Assert.IsEmpty(sounds, $"No sound plays while the hands hold: {string.Join(", ", sounds)}");
            Assert.Less(loudestWhileHolding, 0.0005f, $"Total silence at the listener while the hands hold: peak {loudestWhileHolding:F5}.");
            Assert.IsTrue(impactHeard, "Then the impact.");

            // With the Game view's Mute Audio on, the listener gives out nothing at all, so neither the impact nor the
            // silence before it can be measured there; the sources themselves are checked above either way.
            bool muted = false;
#if UNITY_EDITOR
            muted = UnityEditor.EditorUtility.audioMasterMute;
#endif
            if (muted)
            {
                Debug.Log("[L08 reveal] the Editor is muted: the loudness of the impact and of the silence before it was not measured.");
            }
            else
            {
                Assert.Greater(loudestAtImpact, 0.01f, $"And it is heard: peak {loudestAtImpact:F3} (this also shows the listener is measured, so the silence above is real).");
            }

            Assert.That(darkAt, Is.InRange(14.95, 15.2), $"With the cut to black on the impact: dark at {darkAt:F2} s.");

            // The title alone, held: no END line, and the slot for a final line under it is empty and shows nothing. Then
            // the credits over the same black (since 22 Dec, once they had been written), then the main menu.
            string menu = ui.MenuScene;
            var texts = new HashSet<string>();
            var under = new HashSet<string>();
            var stages = new HashSet<string>();
            yield return WaitRealUntil(() =>
            {
                if (ui.MessageText != null)
                {
                    texts.Add(ui.MessageText);
                }

                if (ui.MessageSubtitle != null)
                {
                    under.Add(ui.MessageSubtitle);
                }

                stages.Add(ending.Stage);
                return ui.TopScreen == "Credits";
            }, 30f);
            string seen = $"Texts {string.Join(" | ", texts)}; under them {string.Join(" | ", under)}; stages {string.Join(", ", stages)}";
            Assert.That(texts, Is.EquivalentTo(new[] { "THE SPACE BETWEEN" }), $"Only the title. {seen}");
            Assert.IsEmpty(under, $"The final line has not been written yet, so nothing stands under the title. {seen}");
            Assert.That(stages, Has.Member("Title"), seen);
            Assert.That(stages, Has.No.Member("Final line").And.No.Member("End"), $"No empty wait for a final line, no END line. {seen}");
            Assert.AreEqual("Credits", ui.TopScreen, $"The credits follow the title. {seen}");
            yield return WaitReal(1f);
            Assert.Greater(ui.Darkness, 0.99f, "Over the same black.");
            UnityEngine.UIElements.VisualElement page = ui.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            Assert.Less(LayerOf(page, "Fader"), LayerOf(page, "Screens"), "The black lies behind the credits, not over them.");
            Assert.AreEqual(Level08, SceneManager.GetActiveScene().name, "The credits belong to the ending: nothing loads before they are over.");
            ui.Back();
            yield return WaitRealUntil(() => SceneManager.GetActiveScene().name == menu, 15f);
            Assert.AreEqual(menu, SceneManager.GetActiveScene().name, "Then the main menu.");
        }

        private static int LayerOf(UnityEngine.UIElements.VisualElement page, string layer)
        {
            return page.IndexOf(UnityEngine.UIElements.UQueryExtensions.Q(page, layer));
        }

        // With a final line written in, it stands under the title until both fade. The scene itself stays without one.
        [UnityTest, Timeout(90000)]
        public IEnumerator Level08_Ending_AFinalLine_StandsUnderTheTitle_OnceItIsWritten()
        {
            yield return Load(Level08);
            FacilityUI ui = FacilityUI.Current;
            EndingSequence ending = Object.FindAnyObjectByType<EndingSequence>(FindObjectsInactive.Include);
            System.Reflection.FieldInfo slot = typeof(EndingSequence).GetField("finalLine", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsTrue(string.IsNullOrEmpty((string)slot.GetValue(ending)), "The game itself holds no text there: the author writes it.");
            slot.SetValue(ending, "Only for this test.");
            ui.FadeToDark(0f);
            ending.Begin();
            yield return WaitRealUntil(() => ui.MessageText != null, 6f);
            Assert.AreEqual("THE SPACE BETWEEN", ui.MessageText);
            Assert.IsNull(ui.MessageSubtitle, "The title comes first, alone.");
            yield return WaitRealUntil(() => ui.MessageSubtitle != null, 8f);
            Assert.AreEqual("Only for this test.", ui.MessageSubtitle, "Then the final line, exactly as it is written.");
            Assert.AreEqual("THE SPACE BETWEEN", ui.MessageText, "Under the title, not in its place.");
            float shownAt = Time.realtimeSinceStartup;
            yield return WaitRealUntil(() => ui.MessageSubtitle == null, 15f);
            Assert.Greater(Time.realtimeSinceStartup - shownAt, 4f, "It stays long enough to be read.");
            yield return WaitRealUntil(() => ui.TopScreen == "Credits", 6f);
            Assert.AreEqual("Credits", ui.TopScreen, "Then the credits.");
        }

        //==================== CREDITS AND SUBTITLES =====================
        // Every line of the credits is on the page, no template bracket is left in them, the closing lines come to rest in
        // the middle of the screen, and then the menu is back.
        [UnityTest, Timeout(90000)]
        public IEnumerator Credits_ShowEveryLine_RestOnTheClosingLines_ThenGiveTheMenuBack()
        {
            yield return LoadByName("MainMenu");
            yield return WaitRealUntil(() => FacilityUI.Current != null && FacilityUI.Current.TopScreen == "Main Menu" && !FacilityUI.Current.LoadingVisible, 15f);
            FacilityUI ui = FacilityUI.Current;
            const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var lines = (List<string>)typeof(FacilityUI).GetField("credits", Hidden).GetValue(ui);
            Assert.IsTrue(ui.HasCredits, "The credits are written.");
            Assert.IsFalse(lines.Exists(line => line.Contains("[") || line.Contains("]")), "No bracket of the template is left in them.");

            // Faster than in the game, so the test sees the whole roll.
            typeof(FacilityUI).GetField("creditsSpeed", Hidden).SetValue(ui, 1200f);
            Assert.IsTrue(ui.Choose("Credits"), "The main menu offers them.");
            yield return null;
            Assert.AreEqual("Credits", ui.TopScreen);
            UnityEngine.UIElements.VisualElement page = ui.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            var shown = new HashSet<string>();
            foreach (UnityEngine.UIElements.Label label in UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(UnityEngine.UIElements.UQueryExtensions.Q(page, "Screens")).ToList())
            {
                shown.Add(label.text.ToUpperInvariant());
            }

            foreach (string line in lines)
            {
                string text = line.TrimStart('#', '>').Trim();
                bool plain = line.StartsWith("#") || line.StartsWith(">");
                foreach (string part in plain ? new[] { text } : text.Split(new[] { ':' }, 2))
                {
                    Assert.IsTrue(part.Trim().Length == 0 || shown.Contains(part.Trim().ToUpperInvariant()), $"'{part.Trim()}' is on the page.");
                }
            }

            UnityEngine.UIElements.VisualElement closing = UnityEngine.UIElements.UQueryExtensions.Q(page, null, "fui-credits-closing");
            Assert.NotNull(closing, "They end on the closing lines.");
            float restedSince = -1f, before = float.NaN;
            yield return WaitRealUntil(() =>
            {
                float at = closing.worldBound.center.y;
                restedSince = Mathf.Approximately(at, before) ? (restedSince < 0f ? Time.realtimeSinceStartup : restedSince) : -1f;
                before = at;
                return restedSince > 0f && Time.realtimeSinceStartup - restedSince > 1f;
            }, 15f);
            Assert.Greater(restedSince, 0f, "The closing lines come to rest.");
            Assert.AreEqual(page.worldBound.center.y, closing.worldBound.center.y, page.worldBound.height * 0.02f, "In the middle of the screen.");
            yield return WaitRealUntil(() => ui.TopScreen != "Credits", 10f);
            Assert.AreEqual("Main Menu", ui.TopScreen, "Then the menu is back by itself.");
            Assert.Greater(LayerOf(page, "Fader"), LayerOf(page, "Screens"), "And the interface is in its usual order again.");
        }

        // The words are on screen while they are spoken: not during the beeps before them, not after them, and not while a
        // menu is open. Level 7 plays its own announcement; in Level 6 each of its four is played here.
        [UnityTest, Timeout(180000)]
        public IEnumerator Subtitles_ShowTheSpokenWords_ExactlyWhileTheyAreSpoken()
        {
            yield return Load(Level07);
            NarrationSubtitles subtitles = Object.FindAnyObjectByType<NarrationSubtitles>();
            AudioSource voice = FindNamed("Movement Outside The Permitted Route (level start)").GetComponent<AudioSource>();
            NarrationSubtitles.Line spoken = subtitles.Lines.First(line => line.clip == voice.clip);
            bool early = false;
            yield return WaitRealUntil(() =>
            {
                early |= subtitles.CurrentText != null && voice.time < spoken.from;
                return subtitles.CurrentText != null;
            }, 25f);
            Assert.AreEqual("MOVEMENT OUTSIDE THE PERMITTED ROUTE HAS BEEN DETECTED.", subtitles.CurrentText, "The level's own announcement has its subtitle.");
            Assert.IsFalse(early, "Not during the beeps.");
            Assert.That(voice.time, Is.InRange(spoken.from, spoken.from + 0.5f), "As the words begin.");
            float lastShown = 0f;
            yield return WaitRealUntil(() =>
            {
                lastShown = voice.isPlaying && subtitles.CurrentText != null ? voice.time : lastShown;
                return subtitles.CurrentText == null;
            }, 10f);
            Assert.IsNull(subtitles.CurrentText, "It does not stay on screen.");
            Assert.That(lastShown, Is.InRange(spoken.to - 0.1f, spoken.to + 0.5f), "It goes as the words end.");
            yield return WaitReal(1.5f);
            Assert.IsNull(subtitles.CurrentText, "And stays away.");

            yield return Load(Level06);
            subtitles = Object.FindAnyObjectByType<NarrationSubtitles>();
            int played = 0;
            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                NarrationSubtitles.Line line = source.clip == null ? null : subtitles.Lines.FirstOrDefault(l => l.clip == source.clip);
                if (line == null)
                {
                    continue;
                }

                source.Play();
                source.time = line.from - 0.6f;
                yield return WaitReal(0.35f);
                Assert.IsNull(subtitles.CurrentText, $"{source.name}: nothing before the words.");
                yield return WaitRealUntil(() => source.time > line.from + 0.4f, 3f);
                Assert.AreEqual(line.text.ToUpperInvariant(), subtitles.CurrentText, $"{source.name}: the words.");
                if (played == 0)
                {
                    FacilityUI.Current.OpenPause();
                    yield return null;
                    yield return null;
                    Assert.IsTrue(FacilityUI.Current.IsPaused, "Paused.");
                    Assert.IsNull(subtitles.CurrentText, "No subtitle over the pause menu.");
                    FacilityUI.Current.Resume();
                    yield return null;
                }

                source.time = line.to - 0.15f;
                yield return WaitReal(0.7f);
                Assert.IsNull(subtitles.CurrentText, $"{source.name}: nothing after the words.");
                source.Stop();
                played++;
            }

            Assert.AreEqual(4, played, "Level 6 has four announcements.");
        }

        // The checkpoint of the last level: the walkway, from its start. It is saved on the walkway, never during the
        // fall, with no message, and both Restart and Continue put the protagonist back at the start of the walkway.
        [UnityTest, Timeout(120000)]
        public IEnumerator Level08_Checkpoint_IsTheWalkwayStart_NotSavedDuringTheFall_RestartAndContinueReturnThere()
        {
            GameProgress.Clear();
            yield return Load(Level08);
            FacilityUI ui = FacilityUI.Current;
            RoomReset walkway = RoomReset.FindContaining(new Vector3(60f, 1f, 0f));
            Assert.NotNull(walkway, "The walkway is a section of its own.");
            TeleportToFeet(new Vector3(60f, 0f, 0f));
            yield return WaitReal(0.5f);
            Assert.AreEqual(Level08, GameProgress.Scene, "On the walkway, the progress is saved.");
            int room = GameProgress.Room;
            Assert.IsTrue(walkway.PlayerInside, "Standing on the walkway.");
            Assert.IsTrue(string.IsNullOrEmpty(ui.MessageText) || ui.MessageText.Trim().Length == 0, $"Saving shows nothing on screen: '{ui.MessageText}'.");

            // Restart from the walkway: back at its start.
            ui.RestartCheckpoint();
            yield return WaitRealUntil(() => !ui.IsReturning && player.enabled && !player.ControlLocked && player.IsGrounded, 8f);
            float restartX = X;
            Debug.Log($"[L08 checkpoint] restart puts the protagonist at {player.transform.position}");
            Assert.That(restartX, Is.InRange(21.5f, 25f), $"Restart returns to the start of the walkway: x {restartX:F2}.");

            // The fall saves nothing.
            Teleport(new Vector3(114f, 1.0f, 0f));
            yield return WaitReal(0.4f);
            Press(keyboard.dKey);
            var director = FindNamed("Final Reveal (L08: the fall, the hand, the title)").GetComponent<UnityEngine.Playables.PlayableDirector>();
            yield return WaitRealUntil(() => director.state == UnityEngine.Playables.PlayState.Playing, 8f);
            yield return ReleaseAll();
            yield return WaitRealUntil(() => director.time > 9.0, 14f);
            Assert.AreEqual(Level08, GameProgress.Scene, "During the fall, the save is unchanged.");
            Assert.AreEqual(room, GameProgress.Room, "Still the walkway.");

            // Continue (as from the main menu after quitting here): the start of the walkway again.
            ui.ContinueGame();
            PlaceholderPlayerController before = player;
            yield return WaitRealUntil(() => { var p = Object.FindAnyObjectByType<PlaceholderPlayerController>(); return p != null && p != before; }, 15f);
            yield return null;
            Gather();
            ui = FacilityUI.Current;
            yield return WaitRealUntil(() => !ui.IsArriving && player.enabled && player.IsGrounded, 10f);
            yield return WaitForTheWalkIn();
            Debug.Log($"[L08 checkpoint] continue puts the protagonist at {player.transform.position}");
            Assert.AreEqual(Level08, SceneManager.GetActiveScene().name, "Continue loads the last level.");
            Assert.That(X, Is.InRange(21.5f, 25f), $"Continue returns to the start of the walkway: x {X:F2}.");
            Assert.IsTrue(player.gameObject.activeInHierarchy && !FacilityUI.Current.IsCutscene, "With control, ready to walk again.");
        }
    }
}
