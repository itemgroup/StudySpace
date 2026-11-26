using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace StudySpace
{
    public sealed class StudySpaceController : MonoBehaviour
    {
        private sealed class SeatProposal
        {
            public DecisionRequest Request;
            public LLMDecision Decision;
            public TraceTurn Turn;
        }

        private sealed class VisitorGroup
        {
            public int Id;
            public string Owner;
            public StudySpaceParty Party;
            public GuidanceSession Session = new GuidanceSession();
            public TraceTurn Turn;
            public float DepartureAt = -1;
            public bool Departing;
        }
        [Serializable]
        public sealed class GroupInfo
        {
            public int id, visitors, seated;
            public bool active, departing;
            public string[] seats;
            public float departureAt;
        }
        private readonly List<VisitorGroup> groups = new List<VisitorGroup>();
        private VisitorGroup activeGroup;
        private int groupSequence;
        private string GroupOwner => activeGroup.Owner;
        [SerializeField, Min(1)] private float reservationSeconds = 30f;
        [SerializeField, Min(1)] private float waitSeconds = 60f;
        private readonly List<SeatState> seats = new List<SeatState>();
        private readonly List<RouteState> routes = new List<RouteState>();
        private readonly SeatOccupancy occupancy = new SeatOccupancy();
        private GuidanceSession session => activeGroup.Session;
        private readonly InteractionTrace trace = new InteractionTrace();
        private readonly Dictionary<string, SpriteRenderer> seatViews = new Dictionary<string, SpriteRenderer>();
        private readonly Dictionary<string, bool> seatBaseQuiet = new Dictionary<string, bool>();
        private readonly Dictionary<string, StudyNpcActivity> seatNpcs = new Dictionary<string, StudyNpcActivity>();
        private readonly HashSet<StudySpaceCharacter> temporaryStudents = new HashSet<StudySpaceCharacter>();
        private readonly Dictionary<StudySpaceCharacter, float> studentDepartureAt = new Dictionary<StudySpaceCharacter, float>();
        [SerializeField] private bool autonomousStudents = true;
        private float nextStudentArrival;
        private readonly HashSet<string> releasedSeats = new HashSet<string>();
        private readonly Dictionary<string, GameObject> npcLabels = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, SeatLocation> locations = LibraryLayout.Seats.ToDictionary(seat => seat.Id);
        private readonly AisleNavigation navigation = new AisleNavigation();
        private StudySpacePanel panel;
        private StudySpaceCharacter guideCharacter;
        private StudySpaceParty party;
        private LineRenderer routeLine;
        private SpriteRenderer libraryBackground; // cached so we can tint it by wall-clock phase
        private Color baseBackgroundTint = new Color(0.93f, 0.89f, 0.79f);

        private InputField requestInput;
        private InputField apiKeyInput;
        private Text statusText;
        private Button sendButton;
        private Button occupyButton;
        private Transform librarian;
        private Vector3 librarianStart;
        private Coroutine movement;
        private Coroutine timedDemo;
        private TraceTurn movingTurn;
        private TraceTurn groupTurn;
        private SeatProposal proposal;
        private float waitStarted = -1;
        private float waitDeadline = -1;
        private float holdDeadline;
        private bool waitExpired;
        private bool autoGuide;
        private bool departingGroup;
        private bool relocating;
        private bool returningToReception;
        private bool layoutLimitShown;
        private Coroutine doorDuty;
        private float nextDoorDutyAt;
        private bool librarianAtDoor;
        private bool guideActive;
        private int waitFit;
        private int lastWaitSecond = -1;
        private UnityWebRequest activeRequest;
        private int requestVersion;
        private bool isRequestPending;
        private const string DeepSeekUrl = "https://api.deepseek.com/chat/completions";
        // Must stay identical to systemPrompt in Backend/server.mjs.
        private const string DeepSeekSystemPrompt =
            "You are StudySpace's constrained seat-decision module. Return one JSON object. " +
            "For GUIDE or REROUTE, select all seat_ids from exactly one supplied candidate_options entry. " +
            "These groups already meet hard_requirements, availability, same-desk seating and aisle reachability. " +
            "hard_requirements is the reconciled latest request and overrides conflicting requirements in interaction_history. " +
            "A deliberate move to the Discussion zone already removes the earlier quiet requirement. Do not ask whether to abandon that earlier requirement. " +
            "Respect excludedZones and requestedSide. Seat IDs mentioned as the current location are context; use hard_requirements.requestedSeatIds for the destination. " +
            "Compare their soft_preferences using the supplied quiet, power, accessibility, peak noise and distance facts. Explain the choice briefly in the user's language. " +
            "Use GUIDE for a new request and REROUTE when a world_event triggers a new decision. The event can be target_seat_occupied, seat_released or relocation_requested. " +
            "If the request is ambiguous, return ASK with a concise question. If no candidate fits, return WAIT. Both use an empty seat_ids array. " +
            "Do not invent seats or routes. Return action, seat_ids, message, reason, hard_requirements_met, matched_preferences and unmet_preferences. " +
            "Example JSON: {\"action\":\"GUIDE\",\"seat_ids\":[\"S2\"],\"message\":\"S2 is available.\",\"reason\":\"The seat has power and is quiet.\",\"hard_requirements_met\":true,\"matched_preferences\":[\"quiet\"],\"unmet_preferences\":[]}";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindObjectOfType<StudySpaceController>() == null)
                new GameObject("StudySpaceController").AddComponent<StudySpaceController>();
        }

        private void Start()
        {
            BuildWorld();
            BuildUi();
            ResetDemo();
        }

        private void BuildWorld()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.orthographic = true;
            cam.rect = new Rect(0f, 0f, 0.70f, 1f);
            float viewportAspect = (Screen.width * cam.rect.width) / Mathf.Max(1f, Screen.height);
            cam.orthographicSize = Mathf.Max(5.15f, 17.9f / (2f * viewportAspect));
            cam.transform.position = new Vector3(0, 0, -10);

            EnsureTimeSystem();
            CreateLibraryBackground();
            ApplyAmbientTint(); // apply current wall-clock tint immediately -- no flash
            TimeDisplay.Create();
            ReceptionDesk.Create();
            guideCharacter = StudySpaceCharacter.Create("Librarian NPC", (Vector3)LibraryLayout.ReceptionChairPos, new Color(0.08f, 0.4f, 0.38f), true);
            librarian = guideCharacter.transform;
            librarianStart = librarian.position;
            guideCharacter.SitHere(Vector2.down); // face the counter + visitors below
            nextDoorDutyAt = Time.unscaledTime + UnityEngine.Random.Range(20f, 35f);
            CreateVisitorGroup();
            foreach (SeatLocation location in LibraryLayout.Seats)
            {
                // The illustrated armchairs already have visible wraparound backs.
                if (location.Zone != "Discussion") StudySpaceChairBack.Create(location);
                AddSeat(location.Id, false, location.Zone != "Discussion", location.Power,
                    location.Accessible, location.Zone, 0, location.Marker);
            }
            SeatCandidates.AssignAdjacency(seats);
            ApplyNpcNoiseInfluence();
            routes.Add(new RouteState { routeId = "Library aisles", blocked = false,
                destinationSeatIds = locations.Keys.ToArray() });
            var lineObject = new GameObject("Current aisle route", typeof(LineRenderer));
            routeLine = lineObject.GetComponent<LineRenderer>();
            routeLine.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            routeLine.startColor = routeLine.endColor = new Color(0.96f, 0.71f, 0.20f, 0.88f);
            routeLine.startWidth = routeLine.endWidth = 0.065f;
            routeLine.sortingOrder = 3;
            routeLine.numCornerVertices = 4;
            routeLine.numCapVertices = 4;
        }

        private void BuildUi()
        {
            panel = new GameObject("StudySpace UI").AddComponent<StudySpacePanel>();
            gameObject.AddComponent<StudySpaceDemoTools>().Initialize(this);
            panel.Build(SubmitRequest, OccupyCurrentTarget, StartTimedDemo, ResetDemo, () => ConfirmProposal(),
                ContinueWaiting, EditRequest, CancelSearch, LeaveGroup, ToggleAutoGuide, NavigateTrace, SelectTrace, CopyTrace);
            requestInput = panel.Request;
            apiKeyInput = panel.ApiKey;
            statusText = panel.Status;
            sendButton = panel.Send;
            occupyButton = panel.Occupy;
            panel.BuildReceptionControls(() => NextGroup(), CycleGroup);
        }

        private VisitorGroup CreateVisitorGroup()
        {
            var group = new VisitorGroup { Id = ++groupSequence, Owner = "visitors:" + groupSequence,
                Party = gameObject.AddComponent<StudySpaceParty>() };
            group.Party.Initialize(locations, navigation);
            group.Party.GroupNumber = group.Id;
            group.Party.MemberSeated += id =>
            {
                if (!occupancy.MarkSeated(group.Owner, id)) return;
                RecordSceneEvent($"Group {group.Id}: {id} seated", group.Turn, false);
                RefreshSeatColors();
            };
            group.Party.MemberClearedChair += id => { ReleaseSeat(group.Owner, id); UpdateControls(); };
            group.Party.Arrived += () => OnPartySeated(group);
            group.Party.Departed += () => OnGroupDeparted(group);
            groups.Add(group);
            activeGroup = group;
            party = group.Party;
            return group;
        }

        public GroupInfo[] InspectGroups() => groups.Select(group => new GroupInfo
        {
            id = group.Id, visitors = group.Party.Count, seated = group.Party.SeatedCount,
            active = group == activeGroup, departing = group.Departing,
            seats = occupancy.OwnedBy(group.Owner), departureAt = group.DepartureAt
        }).ToArray();

        private bool CanChangeReception => !isRequestPending && timedDemo == null && !departingGroup &&
            movement == null && !party.IsMoving && proposal == null && !relocating && waitDeadline < 0 && !waitExpired;

        public bool NextGroup()
        {
            if (!CanChangeReception || !HasGroupSeats || party.SeatedCount != party.Count) return false;
            var waiting = groups.FirstOrDefault(group => group != activeGroup && !group.Departing && group.Party.Count == 0 && !occupancy.HasOwner(group.Owner));
            if (waiting == null) CreateVisitorGroup();
            else { activeGroup = waiting; party = waiting.Party; }
            ShowReception();
            returningToReception = true;
            movement = StartCoroutine(ReturnToEntrance());
            UpdateControls();
            return true;
        }

        public bool SelectGroup(int id)
        {
            var group = groups.FirstOrDefault(item => item.Id == id && !item.Departing);
            if (group == null || group == activeGroup || !CanChangeReception) return false;
            activeGroup = group;
            party = group.Party;
            ShowReception();
            return true;
        }

        private void CycleGroup()
        {
            int index = groups.IndexOf(activeGroup);
            for (int offset = 1; offset < groups.Count; offset++)
                if (SelectGroup(groups[(index + offset) % groups.Count].Id)) return;
        }

        private void ShowReception()
        {
            ClearWait();
            groupTurn = activeGroup.Turn;
            holdDeadline = 0;
            layoutLimitShown = false;
            StopMovement("Reception changed to group " + activeGroup.Id);
            requestInput.text = session.Current(seats, routes, LibrarianPosition())?.user_request ?? "";
            statusText.text = HasGroupSeats ? "Enter a request to change this group's seats." : "Tell me what the next group needs.";
            panel.ShowResult("Group " + activeGroup.Id, HasGroupSeats ? string.Join(", ", occupancy.OwnedBy(GroupOwner)) : "New visitors",
                "Other groups keep their seats. Use the Group button to return to them.");
            RefreshSeatColors();
            UpdateControls();
        }

        private IEnumerator ReturnToEntrance()
        {
            var chairPos = LibraryLayout.ReceptionChairPos;
            var path = navigation.FindExactPath(librarian.position, chairPos);
            if (path.Count == 0) // fallback -- desk blocked, stand by the side
                path = navigation.FindExactPath(librarian.position, LibraryLayout.Entrance + Vector2.up * 1.2f);
            routeLine.positionCount = path.Count;
            routeLine.SetPositions(path.Select(point => new Vector3(point.x, point.y, -0.1f)).ToArray());
            panel.SetJourney("The librarian is returning to the reception desk.");
            yield return null;
            foreach (Vector2 waypoint in path)
            {
                Vector3 target = new Vector3(waypoint.x, waypoint.y, librarian.position.z);
                while ((librarian.position - target).sqrMagnitude > 0.0001f)
                {
                    guideCharacter.Walk(target - librarian.position);
                    librarian.position = Vector3.MoveTowards(librarian.position, target, 1.8f * Time.deltaTime);
                    yield return null;
                }
            }
            routeLine.positionCount = 0;
            returningToReception = false;
            movement = null;
            guideCharacter.SitHere(Vector2.down); // sit back behind the counter facing visitors
            panel.SetJourney("Ready for group " + activeGroup.Id + ". Enter the new group's requirements.");
            UpdateControls();
        }

        // ---------------------------------------------------------------------
        // Random "walk down to the door and greet" duty for the librarian
        // ---------------------------------------------------------------------

        private void TickDoorDuty(float now)
        {
            if (doorDuty != null || librarianAtDoor || now < nextDoorDutyAt) return;
            if (isRequestPending || timedDemo != null || departingGroup || relocating ||
                returningToReception || movement != null || proposal != null || guideActive ||
                waitDeadline >= 0 || waitExpired)
            {
                // Busy: try again a little later instead of firing the moment
                // the librarian becomes free.
                nextDoorDutyAt = now + UnityEngine.Random.Range(8f, 16f);
                return;
            }
            doorDuty = StartCoroutine(DoorDuty());
        }

        private IEnumerator DoorDuty()
        {
            librarianAtDoor = true;
            panel.SetJourney("The librarian walks down to greet visitors at the door.");
            yield return WalkLibrarianTo(LibraryLayout.DoorGreetingSpot);
            guideCharacter.Stand(Vector2.down); // face the doorway
            AdminSpeechBubble.Show(librarian, "Welcome! Looking for a seat?", 2.8f);
            float until = Time.unscaledTime + UnityEngine.Random.Range(6f, 10f);
            while (Time.unscaledTime < until && !isRequestPending && !departingGroup) yield return null;
            doorDuty = null;
            librarianAtDoor = false;
            nextDoorDutyAt = Time.unscaledTime + UnityEngine.Random.Range(28f, 48f);
            if (isRequestPending || departingGroup || returningToReception) yield break;
            returningToReception = true;
            movement = StartCoroutine(ReturnToEntrance());
        }

        private IEnumerator WalkLibrarianTo(Vector2 destination)
        {
            // No gold route is drawn here: that line is reserved for seat guidance.
            List<Vector2> path = navigation.FindExactPath(librarian.position, destination);
            yield return null;
            foreach (Vector2 waypoint in path)
            {
                Vector3 target = new Vector3(waypoint.x, waypoint.y, librarian.position.z);
                while ((librarian.position - target).sqrMagnitude > 0.0001f)
                {
                    guideCharacter.Walk(target - librarian.position);
                    librarian.position = Vector3.MoveTowards(librarian.position, target, 1.8f * Time.deltaTime);
                    yield return null;
                }
            }
        }

        private void CancelDoorDuty()
        {
            bool active = doorDuty != null;
            if (active) { StopCoroutine(doorDuty); doorDuty = null; }
            librarianAtDoor = false;
            nextDoorDutyAt = Time.unscaledTime + UnityEngine.Random.Range(28f, 48f);
            if (active) guideCharacter.Stand(Vector2.down);
        }

        private void RefreshReachability()
        {
            var reachable = new List<string>();
            foreach (SeatState seat in seats)
            {
                List<Vector2> path = navigation.FindPath(librarian.position, locations[seat.seatId]);
                seat.distance = AisleNavigation.Length(path);
                if (path.Count > 0) reachable.Add(seat.seatId);
            }
            if (routes.Count > 0) routes[0].destinationSeatIds = reachable.ToArray();
        }

        private static string FormatPosition(Vector2 position) =>
            string.Format(CultureInfo.InvariantCulture, "({0:0.00}, {1:0.00})", position.x, position.y);

        public SeatState[] InspectSeats() => seats.ToArray();
        public bool IsGroupSeat(string id) => occupancy.IsOwnedBy(id, GroupOwner);
        private bool HasGroupSeats => occupancy.HasOwner(GroupOwner);
        public DecisionRequest PreviewOptions(string text)
        {
            RefreshReachability();
            return new DecisionRequest { user_request = text, hard_requirements = SeatRequirements.FromRequest(text), seats = seats.ToArray(), routes = routes.ToArray() };
        }
        public bool ChooseOption(string text, string[] ids)
        {
            if (isRequestPending || timedDemo != null || departingGroup || returningToReception ||
                ids == null || ids.Any(id => id == null || !locations.ContainsKey(id))) return false;
            if (HasGroupSeats) return false; // Use the conversation to relocate the existing group.
            var preview = PreviewOptions(text);
            preview.selected_candidate = ids;
            var decision = OfflineSeatDecision.Respond(preview);
            ValidationResult validation = DecisionEngine.Validate(decision, preview, seats, routes);
            if (!validation.IsValid || validation.Seat == null) return false;
            ClearWait();
            proposal = null;
            panel.SetSceneEvent("");
            RefreshSeatColors();
            RefreshReachability();
            var request = session.BeginUserTurn(text, seats, routes, LibrarianPosition());
            request.selected_candidate = ids;
            var turn = trace.Begin(text, request.hard_requirements.ToString(), null, JsonUtility.ToJson(request, true));
            turn.ResponseSource = "LOCAL / user-selected candidate";
            turn.Preferences = string.Join(", ", request.Preferences);
            ApplyModelOutput(request, JsonUtility.ToJson(decision), "", turn);
            return ConfirmProposal();
        }

        private void SubmitRequest()
        {
            if (isRequestPending || timedDemo != null || departingGroup || returningToReception || string.IsNullOrWhiteSpace(requestInput.text) ||
                !TryReadKey(out string key)) return;
            panel.SetSceneEvent("");
            BeginUserRequest(requestInput.text.Trim(), key);
        }

        private bool TryReadKey(out string key)
        {
            key = apiKeyInput.text.Trim();
            if (panel.OfflineMode || key.Length > 0) return true;
            statusText.text = "Enter a DeepSeek API key in Settings.";
            return false;
        }

        private void BeginUserRequest(string text, string key)
        {
            CancelDoorDuty();
            // An in-flight guide is abandoned so the new request starts cleanly.
            if (guideActive)
            {
                StopMovement("Interrupted by a new request.");
                party.StopAndWait(keepSeated: true);
            }
            // Librarian greets the visitors with a phase-aware line.
            var greet = TimeSystem.Instance?.LibrarianGreeting ?? "您好！";
            AdminSpeechBubble.Show(librarian, greet, 2.6f);
            relocating = HasGroupSeats;
            if (relocating) session.BeginRelocation();
            else session.CommitRelocation();
            if (!relocating) StopMovement("Stopped for a new user request.");
            ClearWait();
            proposal = null;
            releasedSeats.Clear();
            if (!relocating) party.Clear();
            RefreshSeatColors();
            RefreshReachability();
            DecisionRequest request = session.BeginUserTurn(text, seats, routes, LibrarianPosition());
            if (relocating)
            {
                // A relocation moves the existing party, never replaces or resizes it.
                request.hard_requirements.groupSize = party.Count;
                request.world_event = new WorldChange { type = "relocation_requested",
                    previous_target = string.Join(", ", occupancy.OwnedBy(GroupOwner)) };
            }
            BeginDecision(request, key);
        }

        private void BeginDecision(DecisionRequest request, string key)
        {
            layoutLimitShown = false;
            request.seat_revision = occupancy.Revision;
            request.candidate_options ??= SeatCandidates.Shortlist(request);
            int fixedCapacity = FixedCapacity(request.hard_requirements);
            bool impossible = request.hard_requirements.groupSize < 1 || request.hard_requirements.groupSize > fixedCapacity;
            bool noOptions = request.candidate_options.Length == 0;
            LLMDecision seatRequestIssue = OfflineSeatDecision.CheckSeatRequest(request);
            var payload = new DeepSeekRequest
            {
                messages = new[]
                {
                    new DeepSeekMessage { role = "system", content = DeepSeekSystemPrompt },
                    new DeepSeekMessage { role = "user", content = JsonUtility.ToJson(request) }
                }
            };
            WorldChange change = request.world_event;
            string eventText = change == null ? null : change.Summary + ". Rechecking the group's original requirements from " +
                request.librarian_position + ".";
            string modelInput = $"Model: {payload.model}\nReply format: {payload.response_format.type}\nThinking: {payload.thinking.type}\n" +
                $"Temperature: {payload.temperature.ToString(CultureInfo.InvariantCulture)}\nMaximum output tokens: {payload.max_tokens}\n\n" +
                "SYSTEM PROMPT\n" + payload.messages[0].content + "\n\nUSER CONTEXT\n" + JsonUtility.ToJson(request, true);
            if (panel.OfflineMode) modelInput = "OFFLINE DEMO / deterministic local reply\n" + modelInput;
            var turn = trace.Begin(Redact(request.user_request, key), request.hard_requirements.ToString(), eventText, Redact(modelInput, key));
            turn.EventLabel = "Group " + activeGroup.Id + (change == null ? "" : " · " + change.Summary);
            turn.Preferences = request.Preferences.Length == 0 ? "None" : string.Join(", ", request.Preferences);
            turn.ResponseSource = seatRequestIssue != null ? "LOCAL / requested seat check" : impossible ? "LOCAL / layout capacity" : noOptions ? "LOCAL / current availability" :
                panel.OfflineMode ? "OFFLINE / deterministic local reply" : "DeepSeek API";

            turn.Validation = panel.OfflineMode ? "Checking local options." : "Awaiting DeepSeek response.";
            isRequestPending = true;
            int version = ++requestVersion;
            statusText.text = "Checking the group's requirements and available seats…";
            string title = change == null ? "Finding a seat" : change.occupied ? "Suggested seat taken" :
                change.type == "seat_released" ? "A seat just opened" : "Checking again";
            panel.ShowResult(title, RequirementSummary(request), change?.Summary ?? "Checking the aisles");
            UpdateControls();
            RenderTrace(true);
            if (seatRequestIssue != null || impossible || noOptions)
            {
                isRequestPending = false;
                LLMDecision localDecision = seatRequestIssue ?? (impossible ? new LLMDecision
                {
                    action = "ASK",
                    seat_ids = Array.Empty<string>(),
                    message = $"Even with every seat free, one table can meet these conditions for at most {fixedCapacity}. Edit your request.",
                    reason = "Fixed table capacity."
                } : OfflineSeatDecision.Respond(request));
                ApplyModelOutput(request, JsonUtility.ToJson(localDecision), string.Empty, turn, impossible);
                return;
            }
            if (panel.OfflineMode) StartCoroutine(RequestOfflineDecision(request, turn, version));
            else StartCoroutine(RequestDecision(request, payload, key, turn, version));
        }

        private IEnumerator RequestDecision(DecisionRequest request, DeepSeekRequest payload, string key, TraceTurn turn, int version)
        {
            using (var web = new UnityWebRequest(DeepSeekUrl, "POST"))
            {
                activeRequest = web;
                web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload)));
                web.downloadHandler = new DownloadHandlerBuffer();
                web.SetRequestHeader("Content-Type", "application/json");
                web.SetRequestHeader("Authorization", "Bearer " + key);
                web.timeout = 15;
                yield return web.SendWebRequest();
                if (version != requestVersion) yield break;

                activeRequest = null;
                isRequestPending = false;
                if (web.result != UnityWebRequest.Result.Success)
                {
                    turn.RawOutput = Redact(web.downloadHandler.text, key);
                    Reject(turn, Redact($"DeepSeek request failed (HTTP {web.responseCode}): {web.error}", key));
                    yield break;
                }

                string content;
                try
                {
                    var response = JsonUtility.FromJson<DeepSeekResponse>(web.downloadHandler.text);
                    content = response?.choices?.FirstOrDefault()?.message?.content;
                }
                catch (ArgumentException)
                {
                    turn.RawOutput = Redact(web.downloadHandler.text, key);
                    Reject(turn, "Invalid DeepSeek response envelope.");
                    yield break;
                }
                ApplyModelOutput(request, content, key, turn);
            }
        }

        private IEnumerator RequestOfflineDecision(DecisionRequest request, TraceTurn turn, int version)
        {
            yield return new WaitForSeconds(0.6f);
            if (version != requestVersion) yield break;
            isRequestPending = false;
            ApplyModelOutput(request, JsonUtility.ToJson(OfflineSeatDecision.Respond(request)), string.Empty, turn);
        }

        private void ApplyModelOutput(DecisionRequest request, string content, string key, TraceTurn turn, bool impossible = false)
        {
            turn.RawOutput = Redact(content, key);
            LLMDecision decision;
            try
            {
                if (string.IsNullOrWhiteSpace(content)) throw new FormatException("Empty decision.");
                decision = JsonUtility.FromJson<LLMDecision>(content);
            }
            catch (Exception error) when (error is ArgumentException || error is FormatException)
            {
                Reject(turn, "Invalid decision JSON. Check the raw response and send again.");
                return;
            }
            // A request contains a send-time snapshot. Always validate against the live scene.
            turn.DecisionAction = decision?.action?.ToUpperInvariant();
            turn.TargetSeat = decision?.seat_ids?.FirstOrDefault();
            turn.DecisionMessage = Redact(decision?.message, key);
            ValidationResult result = DecisionEngine.Validate(decision, request, seats, routes);
            if (!result.IsValid)
            {
                Reject(turn, result.Message);
                if (request.seat_revision != occupancy.Revision && DecisionEngine.Validate(decision, request).IsValid)
                    RefreshChangedProposal(decision.seat_ids, key);
                return;
            }

            session.RecordDecision(request, decision, result);
            string action = decision.action.ToUpperInvariant();
            string message = Redact(decision.message, key);
            turn.DecisionAction = action;
            turn.TargetSeat = result.Seat == null ? null : string.Join(", ", decision.seat_ids);
            turn.DecisionMessage = message;
            turn.Validation = "PASS. " + result.Message;
            turn.State = WorldState(request);
            if (result.Seat == null)
            {
                turn.Action = action + ". Guide is stationary.";
                if (action == "WAIT")
                {
                    StartWaiting(request);
                    statusText.text = "We'll check again when a matching table becomes available.";
                }
                else
                {
                    ClearWait();
                    if (!relocating) party.Clear();
                    layoutLimitShown = impossible;
                    statusText.text = message;
                    panel.ShowResult(impossible ? "No table can fit" : "A quick question",
                        RequirementSummary(request), "Edit your request above to continue.");
                }
            }
            else
            {
                bool confirmAutomatically = autoGuide && waitDeadline >= 0;
                ClearWait();
                proposal = new SeatProposal { Request = request, Decision = decision, Turn = turn };
                SeatOption chosen = SeatCandidates.Describe(result.Seats, request.Preferences);
                turn.DecisionEvidence = chosen.Summary + " | " +
                    (chosen.unmet_preferences.Length == 0 ? "No unmet preference" :
                        "Unmet: " + string.Join(", ", chosen.unmet_preferences)) + "\n" + Redact(decision.reason, key);
                statusText.text = message;
                turn.Action = "Recommended " + turn.TargetSeat + ". Awaiting confirmation.";
                string next = relocating ? "Your current seats are kept. Confirm Guide us to change seats." :
                    timedDemo != null ? "An approaching student can take an unheld chair." :
                    "Confirm Guide us to hold these seats.";
                panel.ShowResult("Suggested " + turn.TargetSeat, chosen.Summary, next);
                RefreshSeatColors();
                if (confirmAutomatically && ConfirmProposal()) return;
            }
            UpdateControls();
            RenderTrace();
        }

        private bool ConfirmProposal()
        {
            if (proposal == null || isRequestPending || departingGroup || (HasGroupSeats && !relocating)) return false;
            SeatProposal selected = proposal;
            proposal = null;
            RefreshReachability();
            ValidationResult result = DecisionEngine.Validate(selected.Decision, selected.Request, seats, routes);
            if (!result.IsValid)
            {
                selected.Turn.AddSceneEvent("Confirmation failed: " + result.Message);
                RefreshChangedProposal(selected.Decision.seat_ids, apiKeyInput.text.Trim());
                return false;
            }

            string target = result.Seat.seatId;
            List<Vector2> path = navigation.FindPath(librarian.position, locations[target]);
            if (path.Count == 0)
            {
                RefreshChangedProposal(selected.Decision.seat_ids, apiKeyInput.text.Trim());
                return false;
            }
            float newDeadline = Time.unscaledTime + reservationSeconds;
            string[] oldSeats = occupancy.OwnedBy(GroupOwner);
            if (!occupancy.TryReserve(GroupOwner, selected.Decision.seat_ids, newDeadline))
            {
                RefreshChangedProposal(selected.Decision.seat_ids, apiKeyInput.text.Trim());
                return false;
            }
            StopMovement("Confirmed a new destination.");
            holdDeadline = newDeadline;
            foreach (string id in oldSeats)
            {
                if (party.Members.Any(member => member.LocalChair?.Id == id)) occupancy.BeginLeaving(GroupOwner, id);
                else ReleaseSeat(GroupOwner, id);
            }
            bool wasRelocating = relocating;
            session.CommitRelocation();
            relocating = false;
            activeGroup.DepartureAt = -1;
            groupTurn = selected.Turn;
            activeGroup.Turn = groupTurn;
            groupTurn.AddSceneEvent("Reserved together: " + groupTurn.TargetSeat + ".");
            groupTurn.Action = selected.Decision.action.ToUpperInvariant() + " " + target + ". Guide follows the library aisles after confirmation.";
            groupTurn.Route = string.Join(" -> ", path.Select(point => FormatPosition(point)));
            groupTurn.State = WorldState(selected.Request) + " In transit to " + target + ".";
            SeatOption chosen = SeatCandidates.Describe(result.Seats, selected.Request.Preferences);
            panel.ShowResult("Your seats " + groupTurn.TargetSeat, chosen.Summary, "Follow the gold route.");
            HighlightSeat(target);
            AdminSpeechBubble.Show(librarian, TimeSystem.Instance?.LibrarianSeatFound ?? "这边请。", 3.0f);
            movingTurn = groupTurn;
            // Fresh arrivals walk in through the door and up to the counter first,
            // but only when the librarian is actually at the counter. If the
            // librarian is out greeting at the door, the old door-side flow is used.
            bool gatherAtCounter = !wasRelocating &&
                Vector2.Distance(librarian.position, LibraryLayout.ReceptionChairPos) < 2.0f;
            movement = StartCoroutine(GuideAndLead(target, path, groupTurn, selected.Request,
                selected.Decision.seat_ids, selected.Request.hard_requirements.groupSize, gatherAtCounter));
            UpdateControls();
            RenderTrace();
            return true;
        }

        private IEnumerator GuideAndLead(string targetId, List<Vector2> path, TraceTurn turn, DecisionRequest request,
            string[] seatIds, int groupSize, bool gatherAtCounter)
        {
            guideActive = true;
            if (gatherAtCounter)
            {
                guideCharacter.Stand(Vector2.down);
                AdminSpeechBubble.Show(librarian, "This way to the counter, please.", 2.6f);
                party.GatherAtCounter(groupSize);
                float timeout = Time.unscaledTime + 15f;
                while (party.IsMoving && Time.unscaledTime < timeout && !departingGroup) yield return null;
                List<Vector2> fresh = navigation.FindPath(librarian.position, locations[targetId]);
                if (fresh.Count > 0) path = fresh;
                yield return new WaitForSeconds(0.35f);
            }
            party.Plan(groupSize, seatIds);
            turn.Route = string.Join(" -> ", path.Select(point => FormatPosition(point)));
            yield return MoveLibrarian(targetId, path, turn, request);
            guideActive = false;
        }

        private void RefreshChangedProposal(string[] ids, string key)
        {
            proposal = null;
            AdminSpeechBubble.Show(librarian, TimeSystem.Instance?.LibrarianSeatTaken ?? "我帮您重新找一个。", 3.0f);
            string taken = ids?.FirstOrDefault(id => seats.Any(seat => seat.seatId == id && seat.occupied));
            RefreshSeatColors();
            RefreshReachability();
            DecisionRequest retry = session.Retry(seats, routes, LibrarianPosition(), new WorldChange
            {
                type = taken == null ? "candidate_changed" : "target_seat_occupied",
                previous_target = taken,
                occupied = taken != null
            });
            if (retry != null) BeginDecision(retry, key);
        }

        private int FixedCapacity(SeatRequirements requirements) => SeatCandidates.LargestTable(seats, seat =>
            requirements.MatchesLocation(seat) &&
            (!requirements.quiet || seatBaseQuiet[seat.seatId]) &&
            (!requirements.power || seat.power) && (!requirements.accessible || seat.accessible));

        private static string RequirementSummary(DecisionRequest request)
        {
            string required = "Required: " + request.hard_requirements;
            return request.Preferences.Length == 0 ? required : required + "  |  Prefer: " + string.Join(", ", request.Preferences);
        }

        private void Reject(TraceTurn turn, string reason)
        {
            statusText.text = "Rejected: " + reason;
            turn.Validation = "REJECT. " + reason;
            turn.Action = "No recommendation applied.";
            turn.State = WorldState(null);
            panel.ShowResult("Request needs attention", turn.Constraints, reason);
            UpdateControls();
            RenderTrace();
        }

        private IEnumerator MoveLibrarian(string targetId, List<Vector2> path, TraceTurn turn, DecisionRequest request)
        {
            routeLine.positionCount = path.Count;
            routeLine.SetPositions(path.Select(point => new Vector3(point.x, point.y, -0.10f)).ToArray());
            yield return null;
            foreach (Vector2 waypoint in path)
            {
                Vector3 target = new Vector3(waypoint.x, waypoint.y, librarian.position.z);
                while ((librarian.position - target).sqrMagnitude > 0.0001f)
                {
                    guideCharacter.Walk(target - librarian.position);
                    librarian.position = Vector3.MoveTowards(librarian.position, target, 1.8f * Time.deltaTime);
                    yield return null;
                }
                librarian.position = target;
            }
            guideCharacter.Stand(locations[targetId].Position - (Vector2)librarian.position, true);
            AdminSpeechBubble.Show(librarian, "Enjoy your study!", 2.8f);
            movement = null;
            movingTurn = null;
            returningToReception = false;
            turn.State = WorldState(request) + " Arrived beside " + targetId + ". " + party.SeatedCount + "/" + party.Count + " visitors seated.";
            panel.SetJourney(party.IsMoving ? "Guide arrived. Your group is taking their seats." : party.Count + " visitor(s) seated. The librarian is pointing to your seats.");
            UpdateControls();
            RenderTrace();

            // Wait a moment so the group can start taking their seats and the speech
            // bubble is readable, then the librarian walks back to the entrance
            // to stand by for the next request.
            yield return new WaitForSeconds(2.5f);
            if (!isRequestPending && !departingGroup && timedDemo == null)
            {
                returningToReception = true;
                movement = StartCoroutine(ReturnToEntrance());
            }
        }

        private void OnPartySeated(VisitorGroup group)
        {
            group.DepartureAt = Time.unscaledTime + UnityEngine.Random.Range(60f, 120f);
            if (group != activeGroup) return;
            holdDeadline = 0;
            if (groupTurn != null) groupTurn.State += " All " + party.Count + " visitors are seated.";
            panel.SetJourney("Seated. Next group continues reception; Group switches back for seat changes.");
            UpdateControls();
            RenderTrace();
        }

        private void OccupyCurrentTarget()
        {
            string id = proposal?.Decision.seat_ids[0] ?? occupancy.OwnedBy(GroupOwner).FirstOrDefault();
            if (isRequestPending || timedDemo != null || id == null || !TryReadKey(out string key)) return;
            TrySimulateOccupancy(id, 10f, key);
        }

        private StudySpaceCharacter TrySimulateOccupancy(string id, float staySeconds, string key)
        {
            if (!locations.ContainsKey(id)) return null;
            StudySpaceCharacter student = SpawnStudentNpc(id, "studying", 0,
                new Color(0.66f, 0.38f, 0.27f), enterFromAisle: true);
            if (student == null)
            {
                RecordSceneEvent(id + " is already held or occupied. The arriving student cannot take it.");
                return null;
            }

            student.StartCoroutine(StudentVisit(student, locations[id], staySeconds));
            RecordSceneEvent(id + " reserved by an arriving student");
            RefreshSeatColors();
            if (waitDeadline >= 0)
            {
                waitFit = AvailableTogether(session.Requirements);
                lastWaitSecond = -1;
            }
            if (proposal != null && proposal.Decision.seat_ids.Contains(id))
                RefreshChangedProposal(proposal.Decision.seat_ids, key);
            return student;
        }

        private void StartTimedDemo()
        {
            if (isRequestPending || timedDemo != null || HasGroupSeats || departingGroup || !TryReadKey(out string key)) return;
            ResetDemo();
            autoGuide = true;
            requestInput.text = "Group of 4. Quiet is required.";
            panel.SetSceneEvent("Timed demo · the student arrives before confirmation");
            timedDemo = StartCoroutine(RunTimedDemo(requestInput.text, key));
            UpdateControls();
        }

        private IEnumerator RunTimedDemo(string text, string key)
        {
            yield return null;
            BeginUserRequest(text, key);
            while (isRequestPending) yield return null;
            if (proposal == null)
            {
                FinishTimedDemo("Timed demo needs an initial recommendation");
                yield break;
            }
            yield return new WaitForSeconds(0.95f);
            StudySpaceCharacter student = TrySimulateOccupancy(proposal.Decision.seat_ids[0], 3f, key);
            if (student == null)
            {
                FinishTimedDemo("Timed demo could not reserve the suggested seat");
                yield break;
            }
            while (temporaryStudents.Contains(student)) yield return null;
            FinishTimedDemo();
        }

        private void FinishTimedDemo(string message = null)
        {
            timedDemo = null;
            if (message != null) panel.SetSceneEvent(message);
            UpdateControls();
        }

        private void StopTimedDemo()
        {
            if (timedDemo == null) return;
            StopCoroutine(timedDemo);
            timedDemo = null;
        }

        private void Update()
        {
            if (panel != null)
            {
                TickPopulation(Time.unscaledTime);
                TickSession(Time.unscaledTime);
                TickDoorDuty(Time.unscaledTime);
            }
            ApplyAmbientTint();
        }

        private void ApplyAmbientTint()
        {
            var ts = TimeSystem.Instance;
            if (ts == null) return;
            Color tint = ts.AmbientTint;
            // Slerp base into tint so the bright phase stays bright but night goes blue.
            Color c = Color.Lerp(baseBackgroundTint, tint, 0.85f);
            if (Camera.main != null) Camera.main.backgroundColor = c;
            if (libraryBackground != null) libraryBackground.color = c;
        }

        private static void EnsureTimeSystem()
        {
            if (TimeSystem.Instance != null) return;
            var go = new GameObject("TimeSystem");
            go.AddComponent<TimeSystem>();
        }

        private void TickPopulation(float now)
        {
            foreach (var group in groups.ToArray())
                if (!group.Departing && group.DepartureAt >= 0 && now >= group.DepartureAt)
                {
                    if (group == activeGroup) LeaveGroup();
                    else BeginBackgroundDeparture(group);
                }
            foreach (var item in studentDepartureAt.ToArray())
                if (item.Key == null) studentDepartureAt.Remove(item.Key);
                else if (now >= item.Value)
                {
                    studentDepartureAt.Remove(item.Key);
                    var seat = item.Key.LocalChair;
                    if (seat != null) item.Key.StartCoroutine(DepartStudent(item.Key, seat));
                }
            if (!autonomousStudents || now < nextStudentArrival || timedDemo != null) return;
            var interval = TimeSystem.Instance != null ? TimeSystem.Instance.StudentSpawnInterval : new Vector2(12f, 22f);
            nextStudentArrival = now + UnityEngine.Random.Range(interval.x, interval.y);
            var available = seats.Where(seat => !seat.occupied && navigation.FindPath(LibraryLayout.Entrance, locations[seat.seatId]).Count > 0).ToArray();
            if (available.Length == 0) return;
            SeatState chosen = available[UnityEngine.Random.Range(0, available.Length)];
            var location = locations[chosen.seatId];
            var student = SpawnStudentNpc(chosen.seatId, "reading", 0, location.Outfit, true);
            if (student == null) return;
            var stay = TimeSystem.Instance != null ? TimeSystem.Instance.StudentStaySeconds : new Vector2(60f, 120f);
            student.StartCoroutine(StudentVisit(student, location, UnityEngine.Random.Range(stay.x, stay.y)));
            RecordSceneEvent(chosen.seatId + " reserved by an independent arriving student");
            if (proposal != null && proposal.Decision.seat_ids.Contains(chosen.seatId) && !isRequestPending)
                RefreshChangedProposal(proposal.Decision.seat_ids, apiKeyInput.text.Trim());
        }

        private void TickSession(float now)
        {
            if (holdDeadline > 0 && now >= holdDeadline && occupancy.HasExpiredReservation(GroupOwner, now))
                ExpireReservations();
            if (waitDeadline >= 0 && now >= waitDeadline) ExpireWaiting();
            if (!isRequestPending && releasedSeats.Count > 0) ConsiderReleasedSeats();
            if (waitDeadline >= 0 && !isRequestPending)
            {
                int elapsed = Mathf.Max(0, Mathf.FloorToInt(now - waitStarted));
                if (elapsed != lastWaitSecond)
                {
                    lastWaitSecond = elapsed;
                    panel.SetJourney($"Waiting {elapsed}s / {Mathf.CeilToInt(waitSeconds)}s  ·  best fit {waitFit}/{session.Requirements.groupSize}");
                }
            }
            else if (holdDeadline > 0 && party.IsMoving)
            {
                int left = Mathf.Max(0, Mathf.CeilToInt(holdDeadline - now));
                panel.SetJourney($"Held for {left}s  ·  {party.SeatedCount}/{party.Count} seated");
            }
        }

        private void StartWaiting(DecisionRequest request)
        {
            AdminSpeechBubble.Show(librarian, TimeSystem.Instance?.LibrarianWait ?? "稍等一下。", 3.0f);
            if (waitDeadline < 0)
            {
                waitStarted = Time.unscaledTime;
                waitDeadline = waitStarted + waitSeconds;
            }
            waitExpired = false;
            lastWaitSecond = -1;
            waitFit = AvailableTogether(request.hard_requirements);
            if (party.Count != request.hard_requirements.groupSize)
                party.Plan(request.hard_requirements.groupSize, Array.Empty<string>());
            panel.ShowResult(relocating ? "Keeping your seats while waiting" : "Waiting for a table", RequirementSummary(request),
                $"Waiting 0s / {Mathf.CeilToInt(waitSeconds)}s  ·  best fit {waitFit}/{request.hard_requirements.groupSize}");
            RefreshSeatColors();
        }

        private int AvailableTogether(SeatRequirements requirements)
        {
            string[] requested = requirements.requestedSeatIds ?? Array.Empty<string>();
            if (requested.Length == 0)
                return SeatCandidates.LargestTable(seats, seat => SeatCandidates.Fits(seat, requirements, routes));
            var targets = requested.Select(id => seats.FirstOrDefault(seat => seat.seatId == id)).ToArray();
            if (targets.Any(seat => seat == null || !SeatCandidates.Fits(seat, requirements, routes))) return 0;
            int desk = SeatCandidates.DeskIndex(targets[0].seatId);
            return SeatCandidates.LargestTable(seats, seat => SeatCandidates.DeskIndex(seat.seatId) == desk &&
                SeatCandidates.Fits(seat, requirements, routes));
        }

        private void ConsiderReleasedSeats()
        {
            string[] changed = releasedSeats.OrderBy(id => SeatCandidates.DeskIndex(id)).ThenBy(id => id).ToArray();
            releasedSeats.Clear();
            if (waitDeadline < 0 || !session.WaitingForSeats || (HasGroupSeats && !relocating)) return;

            RefreshReachability();
            waitFit = AvailableTogether(session.Requirements);
            lastWaitSecond = -1;
            if (waitFit < session.Requirements.groupSize)
            {
                RecordSceneEvent(string.Join(", ", changed) + " released. No matching table yet.");
                return;
            }
            if (!TryReadKey(out string key)) return;
            string relevant = changed.FirstOrDefault(id => SeatCandidates.Fits(
                seats.Single(seat => seat.seatId == id), session.Requirements, routes));
            string reopened = relevant ?? changed[0];
            DecisionRequest request = session.Retry(seats, routes, LibrarianPosition(),
                new WorldChange { type = "seat_released", previous_target = reopened, occupied = false });
            if (request != null) BeginDecision(request, key);
        }

        private void ExpireWaiting()
        {
            InvalidateRequest();
            ClearWait();
            waitExpired = true;
            if (!relocating) party.Clear();
            if (trace.Turns.LastOrDefault() is TraceTurn expired)
                expired.State = "Waiting time ended. Manual renewal is required.";
            statusText.text = "Continue with the same requirements, or edit your request.";
            panel.ShowResult("Waiting time ended", "", "Waiting stopped.");
            RecordSceneEvent("Wait expired. A seat release will not restart it.");
            UpdateControls();
        }

        private void ContinueWaiting()
        {
            if (!waitExpired || !TryReadKey(out string key)) return;
            RefreshReachability();
            DecisionRequest request = session.Retry(seats, routes, LibrarianPosition(),
                new WorldChange { type = "wait_renewed", occupied = false });
            if (request == null) return;
            StartWaiting(request);
            RecordSceneEvent("Waiting continued for " + Mathf.CeilToInt(waitSeconds) + " seconds.");
            BeginDecision(request, key);
        }

        private void ClearWait()
        {
            waitStarted = waitDeadline = -1;
            waitExpired = false;
            waitFit = 0;
            lastWaitSecond = -1;
        }

        private void InvalidateRequest()
        {
            if (isRequestPending && trace.Turns.LastOrDefault() is TraceTurn pending)
            {
                pending.Validation = "CANCELLED. No recommendation applied.";
                pending.State = "Request stopped before a reply.";
            }
            ++requestVersion;
            activeRequest?.Abort();
            activeRequest = null;
            isRequestPending = false;
        }

        private void ToggleAutoGuide()
        {
            autoGuide = !autoGuide;
            UpdateControls();
        }

        private void EditRequest()
        {
            if ((HasGroupSeats && !relocating) || departingGroup) return;
            StopTimedDemo();
            InvalidateRequest();
            ClearWait();
            proposal = null;
            layoutLimitShown = false;
            if (!relocating) session.Reset();
            releasedSeats.Clear();
            if (!relocating) party.Clear();
            RefreshSeatColors();
            UpdateControls();
            statusText.text = "Update the request, then find a seat.";
            panel.ShowResult("Edit your request", "", "");
            panel.FocusRequest();
            RecordSceneEvent("Previous search stopped for an edit.");
        }

        private void CancelSearch()
        {
            if (departingGroup) return;
            StopTimedDemo();
            InvalidateRequest();
            ClearWait();
            proposal = null;
            layoutLimitShown = false;
            if (relocating)
            {
                session.CancelRelocation();
                relocating = false;
                RefreshSeatColors();
                statusText.text = "Seat change cancelled. Your existing seats are kept.";
                panel.ShowResult("Keeping your seats", "", "Enter another request whenever you want to change seats.");
                RecordSceneEvent("Relocation cancelled; existing seats retained.");
                UpdateControls();
                return;
            }
            session.Reset();
            if (HasGroupSeats)
            {
                LeaveGroup();
                return;
            }
            party.Clear();
            RefreshSeatColors();
            statusText.text = "Enter a request to start a new search.";
            panel.ShowResult("Search cancelled", "", "");
            RecordSceneEvent("Search cancelled. Later releases will not restart it.");
            UpdateControls();
        }

        private void ExpireReservations()
        {
            holdDeadline = 0;
            StopMovement("Unseated reservations expired.");
            ReleaseGroupClaims(keepSeated: true);
            party.StopAndWait(keepSeated: true);
            statusText.text = "Unseated reservations were released. Seated visitors can finish or leave.";
            panel.ShowResult("Seat holds expired", "", "Search again when your group is clear of the chairs.");
            RecordSceneEvent("Reservation expired; any seated visitors kept their chairs.");
            UpdateControls();
        }

        private void LeaveGroup()
        {
            if (departingGroup || !HasGroupSeats) return;
            StopTimedDemo();
            InvalidateRequest();
            ClearWait();
            session.Reset();
            proposal = null;
            holdDeadline = 0;
            departingGroup = true;
            activeGroup.Departing = true;
            activeGroup.DepartureAt = -1;
            relocating = false;
            StopMovement("Group leaving its seats.");
            ReleaseGroupClaims(keepSeated: false);
            panel.ShowResult("Leaving your seats", "", "Chairs reopen as visitors reach the aisle.");
            statusText.text = "Your group is heading to the exit.";
            party.LeaveLibrary();
            UpdateControls();
        }

        private void ReleaseGroupClaims(bool keepSeated)
        {
            foreach (string id in occupancy.OwnedBy(GroupOwner))
            {
                SeatState seat = seats.Single(item => item.seatId == id);
                if (keepSeated && seat.availability == SeatAvailability.Seated) continue;
                if (party.Members.Any(member => member != null && member.LocalChair?.Id == id))
                    occupancy.BeginLeaving(GroupOwner, id);
                else ReleaseSeat(GroupOwner, id);
            }
            RefreshSeatColors();
        }

        private void BeginBackgroundDeparture(VisitorGroup group)
        {
            group.Departing = true;
            group.DepartureAt = -1;
            foreach (string id in occupancy.OwnedBy(group.Owner))
            {
                if (group.Party.Members.Any(member => member.LocalChair?.Id == id)) occupancy.BeginLeaving(group.Owner, id);
                else ReleaseSeat(group.Owner, id);
            }
            RecordSceneEvent("Group " + group.Id + " finished studying and is leaving", group.Turn);
            group.Party.LeaveLibrary();
        }

        private void OnGroupDeparted(VisitorGroup group)
        {
            bool wasActive = group == activeGroup;
            groups.Remove(group);
            Destroy(group.Party);
            if (!wasActive) { UpdateControls(); return; }
            CreateVisitorGroup();
            departingGroup = false;
            groupTurn = null;
            ShowReception();
            returningToReception = true;
            movement = StartCoroutine(ReturnToEntrance());
            UpdateControls();
        }

        private void ReleaseSeat(string owner, string id)
        {
            if (!occupancy.Release(owner, id)) return;
            releasedSeats.Add(id);
            RefreshSeatColors();
            RecordSceneEvent(id + " released");
        }

        private void RecordSceneEvent(string message, TraceTurn turn = null, bool showNotice = true)
        {
            (turn ?? trace.Turns.LastOrDefault())?.AddSceneEvent(message);
            if (showNotice) panel.SetSceneEvent(message);
            RenderTrace();
        }

        private void ResetDemo()
        {
            GetComponent<StudySpaceDemoTools>()?.ResetPlanner();
            StopTimedDemo();
            InvalidateRequest();
            ClearWait();
            proposal = null;
            groupTurn = null;
            holdDeadline = 0;
            layoutLimitShown = false;
            autoGuide = departingGroup = relocating = false;
            StopMovement("Session reset.");
            foreach (var group in groups.ToArray())
            {
                group.Party.Clear();
                occupancy.ResetOwner(group.Owner);
                Destroy(group.Party);
            }
            groups.Clear();
            groupSequence = 0;
            CreateVisitorGroup();
            CancelDoorDuty();
            guideActive = false;
            librarian.position = librarianStart;
            guideCharacter.SitHere(Vector2.down);
            foreach (StudySpaceCharacter student in seatNpcs.Values.Where(npc => npc != null).Select(npc => npc.GetComponent<StudySpaceCharacter>()).Concat(temporaryStudents).Distinct().ToArray())
            {
                if (student == null) continue;
                student.StopAllCoroutines();
                Destroy(student.gameObject);
            }
            temporaryStudents.Clear();
            studentDepartureAt.Clear();
            seatNpcs.Clear();
            foreach (var label in npcLabels.Values) if (label != null) Destroy(label);
            npcLabels.Clear();
            foreach (SeatLocation location in locations.Values)
            {
                occupancy.ResetOwner(StudentOwner(location.Id));
                if (location.InitialActivity != null)
                {
                    var student = SpawnStudentNpc(location.Id, location.InitialActivity, location.Noise, location.Outfit);
                    var initStay = TimeSystem.Instance != null ? TimeSystem.Instance.StudentStaySeconds : new Vector2(60f, 120f);
                    studentDepartureAt[student] = Time.unscaledTime + UnityEngine.Random.Range(initStay.x, initStay.y);
                }
            }
            var initInterval = TimeSystem.Instance != null ? TimeSystem.Instance.StudentSpawnInterval : new Vector2(12f, 22f);
            nextStudentArrival = Time.unscaledTime + UnityEngine.Random.Range(initInterval.x, initInterval.y);
            releasedSeats.Clear();
            session.Reset();
            foreach (RouteState route in routes) route.blocked = false;
            ApplyNpcNoiseInfluence();
            trace.Clear();
            requestInput.text = string.Empty;
            statusText.text = "Tell me what you need. I will look for a seat.";
            panel.ShowResult("Ready to help", "", "The librarian is waiting at the entrance.");
            panel.SetSceneEvent("");
            UpdateControls();
            RenderTrace(true);
        }

        private void OnDestroy() => InvalidateRequest();

        private void StopMovement(string reason)
        {
            if (movingTurn != null) movingTurn.State = reason;
            if (movement != null) StopCoroutine(movement);
            movement = null;
            movingTurn = null;
            guideActive = false;
            returningToReception = false;
            guideCharacter.Stand(Vector2.down);
            routeLine.positionCount = 0;
        }

        private string LibrarianPosition() =>
            string.Format(CultureInfo.InvariantCulture, "({0:0.00}, {1:0.00})", librarian.position.x, librarian.position.y);

        private string WorldState(DecisionRequest request)
        {
            string occupancy = request?.world_event == null ? string.Empty : request.world_event.Summary + ". ";
            return occupancy + "Guide at " + LibrarianPosition() + ".";
        }

        private void UpdateControls()
        {
            bool busy = isRequestPending || timedDemo != null || returningToReception;
            bool hasGroup = HasGroupSeats;
            bool canSearch = !busy && !departingGroup;
            requestInput.interactable = canSearch;
            apiKeyInput.interactable = !busy;
            panel.SetBusy(busy, canSearch);
            sendButton.interactable = canSearch;
            occupyButton.interactable = !busy && !departingGroup && (proposal != null || hasGroup);
            panel.SetTimedDemoState(timedDemo != null, canSearch);
            panel.SetSeatActions(
                canConfirm: proposal != null && !busy,
                canContinue: waitExpired && !busy,
                canEdit: (!hasGroup || relocating) && !departingGroup && (waitDeadline >= 0 || waitExpired || proposal != null || layoutLimitShown),
                canCancel: (!hasGroup || relocating) && (relocating || isRequestPending || waitDeadline >= 0 || waitExpired || proposal != null),
                canLeave: hasGroup && !departingGroup,
                groupHasSeated: party.SeatedCount > 0,
                autoGuide: autoGuide,
                canToggleAuto: !departingGroup && timedDemo == null && !hasGroup);
            panel.SetReceptionControls(activeGroup.Id, groups.IndexOf(activeGroup) + 1, groups.Count,
                CanChangeReception && hasGroup && party.Count > 0 && party.SeatedCount == party.Count,
                CanChangeReception && groups.Any(group => group != activeGroup && !group.Departing));
        }

        private void NavigateTrace(int direction)
        {
            trace.SelectRelative(direction);
            RenderTrace(true);
        }

        private void CopyTrace()
        {
            if (trace.Selected == null) return;
            GUIUtility.systemCopyBuffer = trace.Selected.Details();
            statusText.text = "Selected trace copied.";
        }

        private void SelectTrace(int index)
        {
            trace.Select(index);
            RenderTrace(true);
        }

        private void RenderTrace(bool scrollToTop = false) => panel.Render(trace, scrollToTop);

        private static string Redact(string text, string key) =>
            string.IsNullOrEmpty(text) || string.IsNullOrEmpty(key) ? text : text.Replace(key, "[redacted]");

        private void AddSeat(string id, bool occupied, bool quiet, bool power, bool accessible, string zone, float distance, Vector3 position)
        {
            var state = new SeatState { seatId = id, occupied = occupied, quiet = quiet, power = power, accessible = accessible, zone = zone, distance = distance, noiseLevel = 0, nearbyActivities = Array.Empty<string>(), adjacentSeatIds = Array.Empty<string>() };
            seats.Add(state);
            occupancy.Register(state);
            seatBaseQuiet[id] = quiet;
            position.z = -1.8f;
            SpriteRenderer view = StudySpaceSprites.Disc(id, position, new Vector2(0.30f, 0.25f),
                new Color(0.18f, 0.58f, 0.48f, 0.92f), 4);
            seatViews[id] = view;
            CreateWorldLabel(id, position + Vector3.back * 0.1f, 12, Color.white);
        }

        private void HighlightSeat(string id)
        {
            RefreshSeatColors();
            seatViews[id].transform.localScale = new Vector3(0.42f, 0.34f, 1);
        }

        private void CreateLibraryBackground()
        {
            Texture2D texture = Resources.Load<Texture2D>("StudySpace/library_background");
            if (texture == null) return;
            GameObject background = new GameObject("Illustrated Library Background");
            background.transform.position = new Vector3(0, 0, 4);
            SpriteRenderer renderer = background.AddComponent<SpriteRenderer>();
            renderer.sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            renderer.sortingOrder = -20;
            libraryBackground = renderer;
            float targetWidth = 17.6f;
            float scale = targetWidth / renderer.sprite.bounds.size.x;
            background.transform.localScale = new Vector3(scale, scale, 1);
            foreach (Rect surface in LibraryLayout.TableSurfaces)
            {
                var table = new GameObject("Desk surface occlusion", typeof(SpriteRenderer));
                Vector2 center = LibraryLayout.FromPixel(surface.center.x, surface.center.y);
                table.transform.position = new Vector3(center.x, center.y, -0.97f);
                table.transform.localScale = background.transform.localScale;
                var view = table.GetComponent<SpriteRenderer>();
                view.sprite = Sprite.Create(texture, new Rect(surface.x, texture.height - surface.yMax,
                    surface.width, surface.height), Vector2.one * 0.5f, 100);
                if (surface == LibraryLayout.TableSurfaces[6]) ClipRoundSurface(view.sprite, surface.size);
                view.sortingOrder = 2;
            }
        }

        private static void ClipRoundSurface(Sprite sprite, Vector2 pixels)
        {
            const int segments = 48;
            var vertices = new Vector2[segments + 1];
            var triangles = new ushort[segments * 3];
            vertices[0] = pixels * 0.5f;
            for (int index = 0; index < segments; index++)
            {
                float angle = index * Mathf.PI * 2 / segments;
                // OverrideGeometry takes pixel coordinates in the sprite rectangle.
                vertices[index + 1] = vertices[0] + new Vector2(Mathf.Cos(angle) * pixels.x * 0.4995f,
                    Mathf.Sin(angle) * pixels.y * 0.4995f);
                triangles[index * 3] = 0;
                triangles[index * 3 + 1] = (ushort)(index + 1);
                triangles[index * 3 + 2] = (ushort)((index + 1) % segments + 1);
            }
            sprite.OverrideGeometry(vertices, triangles);
        }

        private static string StudentOwner(string seatId) => "student:" + seatId;

        private StudySpaceCharacter SpawnStudentNpc(string seatId, string activity, int noiseStrength, Color color, bool enterFromAisle = false)
        {
            string owner = StudentOwner(seatId);
            if (!occupancy.TryReserve(owner, new[] { seatId }, float.PositiveInfinity)) return null;
            SeatLocation location = locations[seatId];
            Vector3 position = enterFromAisle ? LibraryLayout.Entrance : location.Position;
            StudySpaceCharacter character = StudySpaceCharacter.Create("Student " + seatId + " " + activity, position, color, false, activity);
            if (enterFromAisle) temporaryStudents.Add(character);
            else
            {
                character.SeatAt(location);
                occupancy.MarkSeated(owner, seatId);
            }
            StudyNpcActivity npc = character.gameObject.AddComponent<StudyNpcActivity>();
            npc.activity = activity;
            npc.noiseStrength = noiseStrength;
            seatNpcs[seatId] = npc;
            if (noiseStrength >= 2)
                npcLabels[seatId] = CreateWorldLabel("...", position + new Vector3(0.3f, 0.75f, -2f), 16, new Color(0.53f, 0.33f, 0.17f));
            return character;
        }

        private IEnumerator StudentVisit(StudySpaceCharacter character, SeatLocation seat, float staySeconds)
        {
            string owner = StudentOwner(seat.Id);
            var path = navigation.FindPath(character.transform.position, seat);
            if (path.Count == 0)
            {
                seatNpcs.Remove(seat.Id);
                temporaryStudents.Remove(character);
                ReleaseSeat(owner, seat.Id);
                Destroy(character.gameObject);
                yield break;
            }
            yield return character.WalkAlong(path, 1.75f);
            yield return character.TakeSeat(seat, navigation);
            occupancy.MarkSeated(owner, seat.Id);
            RecordSceneEvent(seat.Id + " occupied");
            RefreshSeatColors();
            studentDepartureAt[character] = Time.unscaledTime + staySeconds;
        }

        private IEnumerator DepartStudent(StudySpaceCharacter character, SeatLocation seat)
        {
            string owner = StudentOwner(seat.Id);
            occupancy.BeginLeaving(owner, seat.Id);
            RecordSceneEvent("Student leaving " + seat.Id + " · chair clears at the aisle");
            RefreshSeatColors();
            yield return character.LeaveChair(navigation);
            seatNpcs.Remove(seat.Id);
            if (npcLabels.TryGetValue(seat.Id, out var label)) { Destroy(label); npcLabels.Remove(seat.Id); }
            ApplyNpcNoiseInfluence();
            ReleaseSeat(owner, seat.Id);
            yield return character.WalkAlong(navigation.FindExactPath(character.transform.position, LibraryLayout.Entrance), 1.45f);
            temporaryStudents.Remove(character);
            Destroy(character.gameObject);
        }

        private void ApplyNpcNoiseInfluence()
        {
            foreach (SeatState seat in seats)
            {
                seat.noiseLevel = 0;
                var activities = new List<string>();
                foreach (var pair in seatNpcs)
                {
                    StudyNpcActivity npc = pair.Value;
                    if (npc == null || npc.noiseStrength <= 0) continue;
                    float distance = Vector2.Distance(locations[seat.seatId].Position, npc.transform.position);
                    if (distance <= 2.35f)
                    {
                        seat.noiseLevel += Mathf.Max(1, npc.noiseStrength - Mathf.FloorToInt(distance / 1.2f));
                        activities.Add(npc.activity + " near " + pair.Key);
                    }
                }
                seat.nearbyActivities = activities.Distinct().ToArray();
                seat.quiet = seatBaseQuiet[seat.seatId] && seat.noiseLevel <= 1;
            }
            RefreshSeatColors();
        }

        private void RefreshSeatColors()
        {
            foreach (SeatState seat in seats)
            {
                seatViews[seat.seatId].transform.localScale = new Vector3(0.30f, 0.25f, 1);
                if (seat.availability == SeatAvailability.Leaving) seatViews[seat.seatId].color = new Color(0.47f, 0.44f, 0.50f);
                else if (seat.availability == SeatAvailability.Reserved) seatViews[seat.seatId].color = new Color(0.96f, 0.76f, 0.36f);
                else if (seat.availability == SeatAvailability.Seated && IsGroupSeat(seat.seatId))
                    seatViews[seat.seatId].color = new Color(0.70f, 0.42f, 0.13f);
                else if (seat.occupied) seatViews[seat.seatId].color = new Color(0.62f, 0.28f, 0.22f, 0.95f);
                else if (proposal?.Decision.seat_ids.Contains(seat.seatId) == true)
                    seatViews[seat.seatId].color = new Color(0.46f, 0.53f, 0.74f, 0.95f);
                else if (seat.noiseLevel >= 2) seatViews[seat.seatId].color = new Color(0.9f, 0.48f, 0.18f, 0.95f);
                else if (seat.quiet) seatViews[seat.seatId].color = new Color(0.18f, 0.62f, 0.48f, 0.95f);
                else seatViews[seat.seatId].color = new Color(0.32f, 0.52f, 0.68f, 0.95f);
            }
            if (panel != null)
            {
                int openSeats = seats.Count(IsOpen);
                int emptyTables = seats.GroupBy(seat => SeatCandidates.DeskIndex(seat.seatId)).Count(table => table.All(IsOpen));
                panel.SetMapCounts(openSeats, emptyTables, seats.Count);
            }
        }

        private static bool IsOpen(SeatState seat) => !seat.occupied;

        private static GameObject CreateWorldLabel(string text, Vector3 position, int size, Color color)
        {
            GameObject go = new GameObject(text + " Label");
            go.transform.position = position;
            TextMesh mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.fontSize = size;
            mesh.characterSize = 0.1f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.color = color;
            mesh.GetComponent<MeshRenderer>().sortingOrder = 10;
            return go;
        }

    }
}


