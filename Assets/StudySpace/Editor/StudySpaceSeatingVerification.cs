using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace StudySpace.Editor
{
    public static class StudySpaceSeatingVerification
    {
        private static IEnumerator running;
        private static double deadline;
        private static readonly List<string> evidence = new List<string>();
        private static string DirectoryPath => Environment.GetEnvironmentVariable("STUDYSPACE_VERIFICATION_OUTPUT")
            ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../studyspace_seating_20261123"));

        [InitializeOnLoadMethod]
        private static void Register() => EditorApplication.update += AutoStart;

        private static void AutoStart()
        {
            if (!SessionState.GetBool("StudySpace.VerifySeating", false) || !EditorApplication.isPlaying ||
                Object.FindObjectOfType<StudySpacePanel>() == null) return;
            SessionState.SetBool("StudySpace.VerifySeating", false);
            Run();
        }

        public static void OpenAndVerify()
        {
            SessionState.SetBool("StudySpace.VerifySeating", true);
            StudySpaceLiveVerification.OpenForReview();
        }

        [MenuItem("StudySpace/Verify seating and visitor NPCs")]
        public static void Run()
        {
            if (running != null || !EditorApplication.isPlaying) return;
            Directory.CreateDirectory(DirectoryPath);
            evidence.Clear();
            evidence.Add("OFFLINE seating and visitor verification / Unity " + Application.unityVersion);
            Application.runInBackground = true;
            deadline = EditorApplication.timeSinceStartup + 240;
            running = Verify();
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            try
            {
                Require(EditorApplication.isPlaying && EditorApplication.timeSinceStartup < deadline,
                    "Verification ended or timed out.");
                if (running.MoveNext()) return;
                Finish("PASS. Whole-group reservations, protected chairs, WAIT, release, expiry, cancellation and Reset verified offline.");
            }
            catch (Exception error)
            {
                Finish("FAIL. " + error.Message);
                Debug.LogException(error);
            }
        }

        private static IEnumerator Verify()
        {
            var controller = Object.FindObjectOfType<StudySpaceController>();
            var panel = Object.FindObjectOfType<StudySpacePanel>();
            var party = Object.FindObjectOfType<StudySpaceParty>();
            panel.UseOfflineDemo(true);
            Press("Reset");
            yield return null;
            ValidateInitialStudents(controller);
            Require(Object.FindObjectsOfType<StudySpaceChairBack>().Length == 24,
                "Desk chair backs were not created for all 24 fixed chairs.");
            Require(Object.FindObjectsOfType<SpriteRenderer>().Any(view =>
                view.name == "Desk surface occlusion" && view.sprite.vertices.Length == 49),
                "Round tabletop did not receive its elliptical occlusion mesh.");
            CaptureWorld("initial-layout.png", Vector2.zero, 10.4f, 1800, 1050);
            CaptureWorld("round-table.png", LibraryLayout.FromPixel(1358, 270), 2.8f, 1000, 900);
            CaptureWorld("lower-desks.png", LibraryLayout.FromPixel(1295, 590), 2.35f, 1440, 760);
            evidence.Add("PASS / Initial students have pelvis-on-cushion contact and face their table. All 24 desk chairs have fixed 3D backrests.");
            evidence.Add("Initial occupied seats: " + string.Join(", ", LibraryLayout.InitialOccupiedIds));

            var preview = new List<StudySpaceCharacter>();
            foreach (SeatLocation seat in LibraryLayout.Seats.Where(item => item.InitialActivity == null))
            {
                var character = StudySpaceCharacter.Create("Chair QA " + seat.Id, seat.Position, seat.Outfit, false, "reading");
                character.SeatAt(seat);
                ValidateSeat(character, seat);
                preview.Add(character);
            }
            CaptureWorld("all-28-chairs.png", Vector2.zero, 10.4f, 1800, 1050);
            foreach (StudySpaceCharacter character in preview) Object.Destroy(character.gameObject);
            double until = EditorApplication.timeSinceStartup + 0.2;
            while (EditorApplication.timeSinceStartup < until) yield return null;
            evidence.Add("PASS / All 28 chair contacts and facing directions checked with the shared seating method.");

            var trace = Read<InteractionTrace>(controller, "trace");
            var session = Read<GuidanceSession>(controller, "session");
            var occupancy = Read<SeatOccupancy>(controller, "occupancy");
            foreach (int count in new[] { 1, 3, 4 })
            {
                panel.Request.text = "Group of " + count + ". Quiet is optional. Power is optional. Accessible is optional.";
                Press("Find a seat");
                while (Read<bool>(controller, "isRequestPending")) yield return null;
                string[] suggested = JsonUtility.FromJson<LLMDecision>(trace.Turns.Last().RawOutput).seat_ids;
                Require(suggested.Length == count && suggested.All(id => Seat(controller, id).availability == SeatAvailability.Available) &&
                    party.Count == 0 && Read<Coroutine>(controller, "movement") == null, "A suggestion changed the room before Guide us.");
                Press("Guide us");
                Require(party.Count == count && suggested.All(id => Seat(controller, id).availability == SeatAvailability.Reserved),
                    "Guide us did not reserve every chair together.");
                if (count == 4)
                {
                    Press("Occupy & replan");
                    Require(trace.Count == 1 && Read<HashSet<StudySpaceCharacter>>(controller, "temporaryStudents").Count == 0 &&
                        suggested.All(id => Seat(controller, id).availability == SeatAvailability.Reserved), "An NPC took a held chair.");
                    evidence.Add("PASS / All four holds were protected from a competing student.");
                    ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, "group-held.png"), 2);
                }
                bool sawSeatingTransition = false;
                float aisleSpacing = float.PositiveInfinity;
                while (party.IsMoving || Read<Coroutine>(controller, "movement") != null)
                {
                    sawSeatingTransition |= party.Members.Any(member => member.AnimationState == "Taking or leaving seat");
                    var walkers = party.Members.Where(member => member.LocalChair == null && member.AnimationState == "Walking").ToArray();
                    for (int a = 0; a < walkers.Length; a++)
                        for (int b = a + 1; b < walkers.Length; b++)
                            aisleSpacing = Mathf.Min(aisleSpacing,
                                Vector2.Distance(walkers[a].transform.position, walkers[b].transform.position));
                    yield return null;
                }
                Require(sawSeatingTransition, "Visitors never animated the chair transition.");
                if (count == 4)
                {
                    Require(!float.IsInfinity(aisleSpacing) && aisleSpacing > 0.26f, "Visitors bunched up while crossing an aisle.");
                    evidence.Add("PASS / Four visitors turned and sat with animated transitions. Closest moving pair in the aisles: " +
                        aisleSpacing.ToString("0.00") + " world units.");
                }
                Require(party.SeatedCount == count, "Visitors failed to take their seats.");
                var seatIds = party.Members.Select(member => member.SeatedSeatId).ToArray();
                var occupiedByParty = controller.InspectSeats().Where(seat => seatIds.Contains(seat.seatId)).ToArray();
                Require(occupiedByParty.Length == count && SeatCandidates.Together(occupiedByParty),
                    "Visitors did not take distinct seats at the same desk.");
                foreach (StudySpaceCharacter member in party.Members)
                    ValidateSeat(member, LibraryLayout.Seats.Single(seat => seat.Id == member.SeatedSeatId));
                if (count == 3 || count == 4)
                {
                    string capture = count == 3 ? "three-visitors.png" : "four-visitors.png";
                    ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, capture), 2);
                    until = EditorApplication.timeSinceStartup + 0.3;
                    while (EditorApplication.timeSinceStartup < until) yield return null;
                }
                evidence.Add("PASS / " + count + " requested, " + party.Count + " visitors generated, seated at " + string.Join(", ", seatIds) + ".");
                if (count == 4)
                {
                    Press("Leave seats");
                    Require(seatIds.All(id => Seat(controller, id).availability == SeatAvailability.Leaving),
                        "A chair opened before its visitor began leaving.");
                    while (party.IsMoving)
                    {
                        foreach (StudySpaceCharacter member in party.Members.Where(item => item != null && item.LocalChair != null))
                            Require(Seat(controller, member.LocalChair.Id).occupied, "Chair released before the aisle was clear.");
                        yield return null;
                    }
                    Require(party.Count == 0 && seatIds.All(id => Seat(controller, id).availability == SeatAvailability.Available),
                        "Visitor departure did not open every chair.");
                    evidence.Add("PASS / Group departure released chairs only after visitors cleared the chair approaches.");
                }
                Press("Reset");
                until = EditorApplication.timeSinceStartup + 0.2;
                while (EditorApplication.timeSinceStartup < until) yield return null;
                Require(party.Count == 0, "Reset retained visitor NPCs.");
            }

            panel.Request.text = "2个人一起学习，必须安静而且必须有电源。";
            Press("Find a seat");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            string occupied = session.TargetSeat;
            Require(occupied != null, "No initial target was suggested.");
            Press("Occupy & replan");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            Require(trace.Count == 2 && trace.Turns[1].DecisionAction == "REROUTE" && party.Count == 0,
                "Unconfirmed conflict did not suggest a replacement.");
            Press("Guide us");
            while (party.IsMoving || Read<Coroutine>(controller, "movement") != null) yield return null;
            Require(party.SeatedCount == 2 && party.Members.All(member => member.SeatedSeatId != occupied),
                "The replacement didn't seat both visitors at open chairs.");
            evidence.Add("GROUP FIRST TRACE\n" + trace.Turns[0].Details());
            evidence.Add("GROUP REPLAN TRACE\n" + trace.Turns[1].Details());
            Press("Reset");
            yield return null;

            Press("3 seats + power");
            Press("Find a seat");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            Require(trace.Count == 1 && trace.Turns[0].DecisionAction == "GUIDE", "The powered group did not get a first recommendation.");
            DecisionRequest input = ModelContext(trace.Turns[0]);
            var firstPreference = JsonUtility.FromJson<LLMDecision>(trace.Turns[0].RawOutput);
            Require(input.hard_requirements.groupSize == 3 && input.hard_requirements.power && !input.hard_requirements.quiet &&
                input.soft_preferences.SequenceEqual(new[] { "quiet" }) && input.candidate_options.Length >= 2 &&
                firstPreference.matched_preferences.Contains("quiet"), "Power and the quiet preference were not represented separately.");
            Press("Occupy & replan");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            Press("Guide us");
            while (party.IsMoving || Read<Coroutine>(controller, "movement") != null) yield return null;
            var changedPreference = JsonUtility.FromJson<LLMDecision>(trace.Turns[1].RawOutput);
            Require(party.Count == 3 && party.SeatedCount == 3 && changedPreference.action == "REROUTE" &&
                changedPreference.unmet_preferences.Contains("quiet") && party.Members.All(member =>
                    controller.InspectSeats().Single(seat => seat.seatId == member.SeatedSeatId).power),
                "The changed scene did not preserve power and report the unmet quiet preference.");
            evidence.Add("PASS / Three powered seats kept on replan. Quiet was a reported preference, not a hard requirement.");
            evidence.Add("PREFERENCE FIRST TRACE\n" + trace.Turns[0].Details());
            evidence.Add("PREFERENCE REPLAN TRACE\n" + trace.Turns[1].Details());
            ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, "preference-replan.png"), 2);
            until = EditorApplication.timeSinceStartup + 0.4;
            while (EditorApplication.timeSinceStartup < until) yield return null;

            Press("Reset");
            panel.Request.text = "Group of 4. Power is required.";
            Press("Find a seat");
            Require(trace.Count == 1 && trace.Turns[0].DecisionAction == "ASK" &&
                trace.Turns[0].ResponseSource == "LOCAL / layout capacity" && Read<float>(controller, "waitDeadline") < 0,
                "The impossible power request should have skipped the waiting queue.");
            ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, "no-fit.png"), 2);
            yield return null;
            evidence.Add("PASS / Four mandatory power outlets are impossible on one desk, so the request was not queued.");
            Press("Edit request");
            panel.Request.text = "Group of 4. Quiet is required.";
            Press("Find a seat");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            Require(trace.Turns.Last().DecisionAction == "GUIDE" && !ModelContext(trace.Turns.Last()).hard_requirements.power,
                "Editing the request retained a removed power requirement.");
            evidence.Add("PASS / Edit request replaced obsolete conditions.");

            Press("Timed seat demo");
            while (trace.Count < 2 || Read<bool>(controller, "isRequestPending")) yield return null;
            string blockedSeat = ModelContext(trace.Turns[1]).world_event.previous_target;
            Require(trace.Turns[0].DecisionAction == "GUIDE" && trace.Turns[1].DecisionAction == "WAIT" &&
                session.WaitingForSeats && party.Count == 4 && party.SeatedCount == 0 &&
                controller.InspectSeats().Single(seat => seat.seatId == blockedSeat).occupied,
                "Timed occupation didn't move the four-person quiet group into WAIT.");
            Require(occupancy.TryReserve("qa round table", new[] { "S17" }, float.PositiveInfinity), "Round-table QA claim failed.");
            Call(controller, "ReleaseSeat", "qa round table", "S17");
            yield return null;
            yield return null;
            Require(trace.Count == 2 && !Read<bool>(controller, "isRequestPending"), "A non-quiet chair triggered a new request.");
            evidence.Add("PASS / Releasing S17 in the discussion zone did not restart the quiet group search.");
            while (!Object.FindObjectsOfType<StudySpaceCharacter>().Any(character => character.SeatedSeatId == blockedSeat))
                yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, "timed-wait.png"), 2);
            while (trace.Count < 3 || Read<bool>(controller, "isRequestPending") || party.IsMoving ||
                Read<Coroutine>(controller, "movement") != null || Read<Coroutine>(controller, "timedDemo") != null)
                yield return null;
            DecisionRequest released = ModelContext(trace.Turns[2]);
            Require(trace.Turns[2].DecisionAction == "REROUTE" && released.world_event.type == "seat_released" &&
                released.world_event.previous_target == blockedSeat && released.user_request == trace.Turns[0].Request &&
                released.hard_requirements.quiet && released.hard_requirements.groupSize == 4 &&
                !released.seats.Single(seat => seat.seatId == blockedSeat).occupied && party.SeatedCount == 4,
                "Automatic resume did not honour the original group size and quiet requirement.");
            Require(!Object.FindObjectsOfType<StudySpaceCharacter>().Any(actor => actor.name.StartsWith("Student " + blockedSeat + " ")),
                "The timed visitor did not leave the library.");
            evidence.Add("PASS / Timed student took " + blockedSeat + ", the quiet group waited, the student left, and the same group automatically seated.");
            evidence.Add("TIMED OCCUPATION TRACE\n" + trace.Turns[1].Details());
            evidence.Add("TIMED RELEASE TRACE\n" + trace.Turns[2].Details());
            ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, "timed-recovery.png"), 2);
            until = EditorApplication.timeSinceStartup + 0.4;
            while (EditorApplication.timeSinceStartup < until) yield return null;

            Press("Reset");
            Press("Timed seat demo");
            while (trace.Count < 2) yield return null;
            string cancelledSeat = ModelContext(trace.Turns[1]).world_event.previous_target;
            Press("Cancel");
            while (Seat(controller, cancelledSeat).occupied) yield return null;
            until = EditorApplication.timeSinceStartup + 0.8;
            while (EditorApplication.timeSinceStartup < until) yield return null;
            Require(trace.Count == 2 && party.Count == 0 && Read<float>(controller, "waitDeadline") < 0,
                "An opening restarted a cancelled wait.");
            evidence.Add("PASS / Cancel removed the waiting party; the scheduled release created no new turn.");

            Press("Reset");
            Require(occupancy.TryReserve("qa timeout", new[] { "S13" }, float.PositiveInfinity), "Could not prepare the timeout test.");
            panel.Request.text = "Group of 4. Quiet is required.";
            Press("Find a seat");
            Require(trace.Turns.Last().DecisionAction == "WAIT", "Expected WAIT for the timeout test.");
            Call(controller, "TickSession", Time.unscaledTime + 61f);
            Require(Read<bool>(controller, "waitExpired") && party.Count == 0, "The 60-second deadline did not end waiting.");
            ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, "wait-expired.png"), 2);
            yield return null;
            Call(controller, "ReleaseSeat", "qa timeout", "S13");
            yield return null;
            Require(trace.Count == 1, "A release restarted an expired wait.");
            Press("Continue waiting");
            while (Read<bool>(controller, "isRequestPending")) yield return null;
            Require(trace.Count == 2 && trace.Turns.Last().DecisionAction == "REROUTE" &&
                ModelContext(trace.Turns.Last()).world_event.type == "wait_renewed" &&
                ModelContext(trace.Turns.Last()).hard_requirements.quiet, "Resuming did not retain the expired request.");
            Require(party.SeatedCount == 0 && !occupancy.HasOwner("visitors"), "Continuing silently booked seats with auto-guide off.");
            evidence.Add("PASS / The 60-second timeout stopped waiting. Continue restarted the same requirements and asked for confirmation.");

            Press("Guide us");
            while (party.SeatedCount == 0) yield return null;
            string[] alreadySeated = party.Members.Where(member => member.SeatedSeatId != null).Select(member => member.SeatedSeatId).ToArray();
            Require(alreadySeated.Length < 4, "Hold expiry test needs a partially seated party.");
            Call(controller, "TickSession", Time.unscaledTime + 31f);
            while (party.IsMoving) yield return null;
            Require(alreadySeated.All(id => Seat(controller, id).availability == SeatAvailability.Seated) &&
                occupancy.OwnedBy("visitors").Length == alreadySeated.Length, "Reservation expiry did not preserve seated visitors.");
            evidence.Add("PASS / The 30-second hold expired for unseated seats only.");

            Press("Reset");
            Press("Timed seat demo");
            while (trace.Count < 2) yield return null;
            Press("Reset");
            until = EditorApplication.timeSinceStartup + 2;
            while (EditorApplication.timeSinceStartup < until) yield return null;
            Require(Read<Coroutine>(controller, "timedDemo") == null && !Read<bool>(controller, "isRequestPending"),
                "Reset left a timed event or request active.");
            Require(party.Count == 0 && trace.Count == 0, "Reset retained group state or traces.");
            int initialStudents = LibraryLayout.InitialOccupiedIds.Count();
            Require(Object.FindObjectsOfType<StudySpaceCharacter>().Length == initialStudents + 1,
                "Reset did not restore the original character count.");
            ValidateInitialStudents(controller);
            ScreenCapture.CaptureScreenshot(Path.Combine(DirectoryPath, "reset.png"), 2);
            evidence.Add($"RESET PASS / {initialStudents} initial students, 1 librarian, 0 visitors, no traces.");
        }

        private static SeatState Seat(StudySpaceController controller, string id) =>
            controller.InspectSeats().Single(seat => seat.seatId == id);

        private static void Call(StudySpaceController controller, string name, params object[] args) =>
            typeof(StudySpaceController).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(controller, args);

        private static DecisionRequest ModelContext(TraceTurn turn)
        {
            const string label = "USER CONTEXT\n";
            int index = turn.ModelInput.IndexOf(label, StringComparison.Ordinal);
            Require(index >= 0, "Trace did not include submitted context.");
            return JsonUtility.FromJson<DecisionRequest>(turn.ModelInput.Substring(index + label.Length));
        }

        private static void ValidateInitialStudents(StudySpaceController controller)
        {
            string[] initial = LibraryLayout.InitialOccupiedIds.ToArray();
            var occupied = controller.InspectSeats().Where(seat => seat.occupied).Select(seat => seat.seatId);
            Require(new HashSet<string>(initial).SetEquals(occupied),
                "Scene occupancy does not match the initial layout.");
            var students = Object.FindObjectsOfType<StudySpaceCharacter>()
                .Where(item => item.name.StartsWith("Student ", StringComparison.Ordinal)).ToArray();
            Require(students.Length == initial.Length, "Unexpected number of fixed students in the scene.");
            foreach (SeatLocation seat in LibraryLayout.Seats.Where(item => item.InitialActivity != null))
            {
                var student = students.Single(item => item.SeatedSeatId == seat.Id);
                ValidateSeat(student, seat);
            }
        }

        private static void ValidateSeat(StudySpaceCharacter character, SeatLocation seat)
        {
            Require(character.SeatedSeatId == seat.Id && Vector2.Distance(character.PelvisPosition, seat.Position) < 0.001f,
                "Pelvis is not aligned to cushion " + seat.Id + ".");
            Require(Vector2.Dot(character.MapForward, seat.Facing) > 0.999f, "Wrong facing for " + seat.Id + ".");
            if (seat.Zone != "Discussion")
            {
                StudySpaceChairBack back = Object.FindObjectsOfType<StudySpaceChairBack>().Single(item => item.SeatId == seat.Id);
                float waistDepth = character.transform.Find("Map perspective/Facing/Body").TransformPoint(new Vector3(0, 0.1f, 0)).z;
                Require(Vector2.Distance(back.CushionContact, seat.Position) < 0.001f &&
                    (seat.Facing.y > 0 ? back.BackCenter.z < waistDepth : back.BackCenter.z > waistDepth),
                    "Chair back has incorrect contact or body occlusion at " + seat.Id + ".");
            }
            foreach (string side in new[] { "Left", "Right" })
            {
                Transform hip = character.transform.Find("Map perspective/Facing/" + side + " hip");
                Vector2 thigh = hip.Find("Knee").position - hip.position;
                Require(Vector2.Dot(thigh.normalized, seat.Facing) > 0.97f, "Knees face away from the table at " + seat.Id + ".");
            }
        }

        private static void CaptureWorld(string name, Vector2 center, float worldHeight, int width, int height)
        {
            var cameraObject = new GameObject("Seating verification render camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.CopyFrom(Camera.main);
            camera.enabled = false;
            camera.rect = new Rect(0, 0, 1, 1);
            camera.transform.position = new Vector3(center.x, center.y, -10);
            camera.orthographicSize = worldHeight * 0.5f;
            camera.aspect = (float)width / height;
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(DirectoryPath, name), pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }

        private static T Read<T>(StudySpaceController controller, string name) =>
            (T)typeof(StudySpaceController).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(controller);

        private static void Press(string name)
        {
            var button = Object.FindObjectsOfType<Button>().Single(item => item.name == name);
            Require(button.interactable, name + " was disabled.");
            button.onClick.Invoke();
        }
        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        private static void Finish(string message)
        {
            EditorApplication.update -= Tick;
            running = null;
            evidence.Add(message);
            File.WriteAllText(Path.Combine(DirectoryPath, "seating-verification.txt"), string.Join("\n\n", evidence));
            Debug.Log(message);
        }
    }
}
