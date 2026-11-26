using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace StudySpace.Editor
{
    // Drives the same callbacks as the visible controls, with the key already entered in Play Mode.
    public static class StudySpaceLiveVerification
    {
        private static IEnumerator running;
        private static double deadline;
        private static bool offline;
        private static readonly List<string> evidence = new List<string>();
        private static string OutputDirectory => Path.GetFullPath(Path.Combine(Application.dataPath,
            "../../../studyspace_alignment_20261123"));
        private static string OutputPath => Path.Combine(OutputDirectory,
            offline ? "offline-verification.txt" : "live-verification.txt");

        [InitializeOnLoadMethod]
        private static void RegisterAutoVerification() => EditorApplication.update += AutoBegin;

        private static void AutoBegin()
        {
            if (!SessionState.GetBool("StudySpace.RunOfflineOnPlay", false) || !EditorApplication.isPlaying) return;
            if (Object.FindObjectOfType<StudySpacePanel>() == null) return;
            SessionState.SetBool("StudySpace.RunOfflineOnPlay", false);
            EditorApplication.update -= AutoBegin;
            RunOffline();
        }

        public static void OpenAndVerifyOffline()
        {
            SessionState.SetBool("StudySpace.RunOfflineOnPlay", true);
            OpenForReview();
        }

        [MenuItem("StudySpace/Open library demo")]
        public static void OpenForReview()
        {
            if (EditorApplication.isPlaying) return;
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
            EditorApplication.isPlaying = true;
        }

        [MenuItem("StudySpace/Verify current live session %&v")]
        public static void Run() => BeginVerification(false);

        [MenuItem("StudySpace/Verify offline session")]
        public static void RunOffline() => BeginVerification(true);

        private static void BeginVerification(bool useOffline)
        {
            if (running != null) return;
            var panel = Object.FindObjectOfType<StudySpacePanel>();
            if (!EditorApplication.isPlaying || panel == null)
            {
                Debug.LogWarning("Enter Play Mode before running the StudySpace live verification.");
                return;
            }
            if (!useOffline && string.IsNullOrWhiteSpace(panel.ApiKey.text))
            {
                panel.Status.text = "Enter your DeepSeek key, then use StudySpace > Verify current live session.";
                Debug.LogWarning("Live verification is waiting for the locally entered DeepSeek key.");
                return;
            }
            offline = useOffline;
            panel.UseOfflineDemo(offline);
            evidence.Clear();
            evidence.Add((offline ? "OFFLINE deterministic verification" : "LIVE DeepSeek verification") + " / Unity " + Application.unityVersion);
            Directory.CreateDirectory(OutputDirectory);
            evidence.Add(DateTimeOffset.Now.ToString("u"));
            deadline = EditorApplication.timeSinceStartup + 150;
            running = Verify(panel);
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            try
            {
                Require(EditorApplication.isPlaying, "Play Mode ended during verification.");
                Require(EditorApplication.timeSinceStartup < deadline, "Live verification timed out.");
                if (running.MoveNext()) return;
                Finish("PASS. " + (offline ? "OFFLINE local replies. " : "LIVE DeepSeek. ") + "Recommendation, pre-confirmation replan, reservation, two traces and Reset verified.");
            }
            catch (Exception error)
            {
                Finish("FAIL. " + error.Message);
                Debug.LogError("StudySpace live verification failed. " + error.Message);
            }
        }

        private static IEnumerator Verify(StudySpacePanel panel)
        {
            var controller = Object.FindObjectOfType<StudySpaceController>();
            Press("Reset");
            yield return null;
            var trace = Read<InteractionTrace>(controller, "trace");
            var seats = Read<List<SeatState>>(controller, "seats");
            var guide = Read<Transform>(controller, "librarian");
            Vector3 entrance = guide.position;
            string[] expectedOccupied = LibraryLayout.InitialOccupiedIds.ToArray();
            int initialCharacterCount = expectedOccupied.Length + 1;
            Require(seats.Count == LibraryLayout.Seats.Count, "Scene count differs from the mapped chair layout.");
            foreach (SeatLocation location in LibraryLayout.Seats.Where(item => item.InitialActivity != null))
            {
                StudySpaceCharacter student = Object.FindObjectsOfType<StudySpaceCharacter>().Single(item => item.name.StartsWith("Student " + location.Id + " "));
                Require(Vector2.Distance(student.PelvisPosition, location.Position) < 0.001f, "A student is not anchored to its chair.");
                Require(student.AnimationState == location.InitialActivity, "Student activity differs from the layout.");
            }
            evidence.Add("LAYOUT PASS / 28 mapped chairs / students anchored to real chair coordinates and activities.");
            Require(Object.FindObjectsOfType<StudySpaceCharacter>().Length == initialCharacterCount,
                "Expected one librarian and one student per initial occupied seat.");
            panel.Request.text = "I need a quiet seat with power.";
            Press("Find a seat");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            Require(trace.Count == 1, "First request did not create exactly one trace.");
            TraceTurn first = trace.Turns[0];
            Require(first.Validation.StartsWith("PASS"), "First model decision was rejected. " + first.Validation);
            Require(first.DecisionAction == "GUIDE" && first.TargetSeat != null, "Expected a first seat recommendation.");
            SeatState original = seats.Single(seat => seat.seatId == first.TargetSeat);
            Require(original.quiet && original.power && !original.occupied, "First seat failed quiet/power/availability checks.");
            Vector3 interruptedPosition = guide.position;
            Require(interruptedPosition == entrance && Read<Coroutine>(controller, "movement") == null,
                "The librarian began guiding before confirmation.");
            evidence.Add("FIRST RECOMMENDATION BEFORE OCCUPANCY\n" + first.Details());
            ScreenCapture.CaptureScreenshot(Path.ChangeExtension(OutputPath, "first.png"), 2);
            double firstCaptureUntil = EditorApplication.timeSinceStartup + 0.3;
            while (EditorApplication.timeSinceStartup < firstCaptureUntil) yield return null;
            interruptedPosition = guide.position;
            Press("Occupy & replan");
            Require(original.occupied, "Occupancy was not committed immediately.");
            Require(trace.Count == 2, "Replan did not create the second trace.");
            TraceTurn second = trace.Turns[1];
            Require(Vector3.Distance(guide.position, interruptedPosition) < 0.02f, "Replan teleported the librarian.");
            Require(Read<LineRenderer>(controller, "routeLine").positionCount == 0, "Old route was still visible while replanning.");
            string context = second.ModelInput.Substring(second.ModelInput.IndexOf("USER CONTEXT\n", StringComparison.Ordinal) + 13);
            DecisionRequest request = JsonUtility.FromJson<DecisionRequest>(context);
            Require(request.user_request == first.Request, "Replan lost the original request.");
            Require(request.hard_requirements.quiet && request.hard_requirements.power, "Replan lost the hard requirements.");
            Require(request.world_event.type == "target_seat_occupied" && request.world_event.previous_target == original.seatId,
                "The second model input omitted the occupancy event.");
            Require(request.seats.Single(seat => seat.seatId == original.seatId).occupied, "The second model input contained stale occupancy.");
            string expectedPosition = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "({0:0.00}, {1:0.00})", interruptedPosition.x, interruptedPosition.y);
            Require(request.librarian_position == expectedPosition, "The second model input contained a stale guide position.");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            Require(second.Validation.StartsWith("PASS"), "Replan model decision was rejected. " + second.Validation);
            Require(second.DecisionAction == "REROUTE" && second.TargetSeat != original.seatId,
                "Expected REROUTE to a different seat.");
            SeatState replacement = seats.Single(seat => seat.seatId == second.TargetSeat);
            Require(replacement.quiet && replacement.power && !replacement.occupied, "Replacement failed the seat requirements.");
            Press("Guide us");
            Require(replacement.availability == SeatAvailability.Reserved, "Confirmation did not reserve the replacement.");
            while (Read<Coroutine>(controller, "movement") != null || Read<StudySpaceParty>(controller, "party").IsMoving) yield return null;
            Require(second.State.Contains("Arrived beside " + replacement.seatId), "Guide failed to reach the replacement approach point.");
            Require(replacement.availability == SeatAvailability.Seated, "The reserved chair was not marked seated.");
            Require(Object.FindObjectsOfType<StudySpaceCharacter>().Length == initialCharacterCount + 2,
                "Expected the new student and one visitor NPC.");
            evidence.Add("FIRST TRACE AFTER INTERRUPTION\n" + first.Details());
            evidence.Add("SECOND TRACE AFTER ARRIVAL\n" + second.Details());
            trace.Select(0);
            panel.Render(trace, true);
            Require(trace.Selected == first, "Cannot revisit the first trace.");
            trace.Select(1);
            panel.Render(trace, true);
            Require(trace.Selected == second, "Cannot revisit the second trace.");
            evidence.Add("Two independent traces are retained and selectable.");
            ScreenCapture.CaptureScreenshot(Path.ChangeExtension(OutputPath, "two-turns.png"), 2);
            double summaryCaptureUntil = EditorApplication.timeSinceStartup + 0.4;
            while (EditorApplication.timeSinceStartup < summaryCaptureUntil) yield return null;
            Press("Full trace");
            ScreenCapture.CaptureScreenshot(Path.ChangeExtension(OutputPath, "full-trace.png"), 2);
            double detailCaptureUntil = EditorApplication.timeSinceStartup + 0.4;
            while (EditorApplication.timeSinceStartup < detailCaptureUntil) yield return null;
            Press("Close trace");
            // Leave both cards visible briefly for recording before the requested Reset.
            double showUntil = EditorApplication.timeSinceStartup + 12;
            while (EditorApplication.timeSinceStartup < showUntil) yield return null;
            Press("Reset");
            yield return null;
            Require(trace.Count == 0 && trace.Selected == null, "Reset left traces in memory.");
            Require(!original.occupied, "Reset did not release the test occupancy.");
            Require(new HashSet<string>(seats.Where(seat => seat.occupied).Select(seat => seat.seatId)).SetEquals(expectedOccupied),
                "Reset changed the initial occupancy distribution.");
            Require(guide.position == entrance, "Reset failed to return the librarian to the entrance.");
            Require(Read<LineRenderer>(controller, "routeLine").positionCount == 0, "Reset left a route behind.");
            Require(Object.FindObjectsOfType<StudySpaceCharacter>().Length == initialCharacterCount,
                "Reset left an extra student model.");
            Require(Read<GuidanceSession>(controller, "session").TargetSeat == null, "Reset left the target selected.");
            evidence.Add($"RESET PASS / {expectedOccupied.Length} original occupied seats / {initialCharacterCount} characters / empty traces and path / guide at entrance.");
            if (offline)
            {
                panel.Request.text = "I need a quiet seat with power.";
                Press("Find a seat");
                Require(Read<bool>(controller, "isRequestPending"), "Offline response was not pending.");
                Press("Reset");
                double cancelUntil = EditorApplication.timeSinceStartup + 0.9;
                while (EditorApplication.timeSinceStartup < cancelUntil) yield return null;
                Require(trace.Count == 0 && Read<GuidanceSession>(controller, "session").TargetSeat == null,
                    "A late offline response repopulated the reset session.");
                Require(guide.position == entrance && Read<LineRenderer>(controller, "routeLine").positionCount == 0,
                    "A late response restarted movement after Reset.");
                evidence.Add("CANCELLATION PASS / Reset discards a pending offline response.");
            }
            ScreenCapture.CaptureScreenshot(Path.ChangeExtension(OutputPath, "reset.png"), 2);
        }

        private static void Press(string name)
        {
            var button = Object.FindObjectsOfType<Button>().Single(item => item.name == name);
            Require(button.interactable, name + " was disabled.");
            button.onClick.Invoke();
        }

        private static T Read<T>(StudySpaceController controller, string name) =>
            (T)typeof(StudySpaceController).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(controller);

        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        private static void Finish(string result)
        {
            EditorApplication.update -= Tick;
            running = null;
            evidence.Add(result);
            File.WriteAllText(OutputPath, string.Join("\n\n", evidence));
            Debug.Log(result + " Evidence saved to studyspace_alignment_20261123.");
        }
    }
}
