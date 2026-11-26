using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace StudySpace
{
    public sealed class StudySpaceDemoTools : MonoBehaviour
    {
        private StudySpaceController controller;
        private bool open, quiet, power, accessible;
        private int people = 1;
        private string input = "I need a quiet seat with power.";
        private string note = "Confirm requirements, then compare up to three options.";
        private string selectedSeat;
        private List<SeatState[]> candidates = new List<SeatState[]>();
        private string candidateRequest;
        private GUISkin skin;
        private Vector2 scroll;
        public void Initialize(StudySpaceController owner) => controller = owner;
        public void ResetPlanner()
        {
            candidates.Clear(); candidateRequest = null; selectedSeat = null;
            people = 1; quiet = power = accessible = false; open = false;
            note = "Confirm requirements, then compare up to three options.";
        }

        private void Update()
        {
            if (open || !Input.GetMouseButtonDown(0) || Camera.main == null ||
                (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) return;
            Vector2 point = Camera.main.ScreenToWorldPoint(Input.mousePosition);
            var nearest = LibraryLayout.Seats.OrderBy(s => Vector2.Distance(s.Marker, point)).First();
            if (Vector2.Distance(nearest.Marker, point) < 0.45f) { selectedSeat = nearest.Id; open = true; }
        }

        private string ConfirmedRequest() => "Group of " + people + ". " +
            (quiet ? "Quiet is required. " : "Quiet is optional. ") +
            (power ? "Power is required. " : "Power is optional. ") +
            (accessible ? "Accessible is required." : "Accessible is optional.");

        private void OnGUI()
        {
            if (controller == null) return;
            var old = GUI.matrix;
            var oldSkin = GUI.skin;
            if (skin == null)
            {
                skin = Instantiate(GUI.skin);
                skin.label.fontSize = 17; skin.button.fontSize = 17; skin.textField.fontSize = 17;
                skin.toggle.fontSize = 17; skin.toggle.fixedHeight = 26;
                skin.label.wordWrap = true;
            }
            GUI.skin = skin;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / 1600f, Screen.height / 900f, 1));
            if (GUI.Button(new Rect(36, 110, 270, 36), "Seat details / Group planner")) open = !open;
            if (open)
            {
                var tint = GUI.color;
                GUI.color = new Color(0.08f, 0.17f, 0.14f, 1);
                GUI.DrawTexture(new Rect(36, 155, 720, 665), Texture2D.whiteTexture);
                GUI.color = tint;
                GUILayout.BeginArea(new Rect(56, 170, 680, 625));
                scroll = GUILayout.BeginScrollView(scroll);
                GUILayout.Label("STUDYSPACE  |  Compare seats & plan a group");
                GUILayout.Label("Same desk = together. Every member must meet the requirements.");
                input = GUILayout.TextField(input, 500, GUILayout.Height(35));
                if (GUILayout.Button("Read requirements from text", GUILayout.Height(30)))
                {
                    var r = SeatRequirements.FromRequest(input);
                    people = r.groupSize; quiet = r.quiet; power = r.power; accessible = r.accessible;
                    candidates.Clear();
                    note = people > 4 ? "This demo supports 1-4 people. Please choose a supported group size." : "Review the recognized requirements below.";
                }
                GUILayout.Label("People (1-4)");
                int nextPeople = GUILayout.Toolbar(people >= 1 && people <= 4 ? people - 1 : -1, new[] { "1", "2", "3", "4" }) + 1;
                if (nextPeople > 0) people = nextPeople;
                quiet = GUILayout.Toggle(quiet, "Quiet required for everyone");
                power = GUILayout.Toggle(power, "Power required for everyone");
                accessible = GUILayout.Toggle(accessible, "Accessible required for everyone");
                GUILayout.Label("Unchecked = optional. These controls override the text when comparing.");
                if (candidateRequest != null && candidateRequest != ConfirmedRequest()) candidates.Clear();
                if (GUILayout.Button("Confirm requirements & find options", GUILayout.Height(36)))
                {
                    candidateRequest = ConfirmedRequest();
                    candidates = SeatCandidates.Find(controller.PreviewOptions(candidateRequest));
                    note = candidates.Count == 0 ? "No qualifying same-desk option. Try fewer people or relax a requirement." : "Closest qualifying options. Choose one to start guidance.";
                }
                GUILayout.Label(note);
                foreach (var group in candidates)
                {
                    string ids = string.Join(" + ", group.Select(s => s.seatId));
                    SeatOption option = SeatCandidates.Describe(group, System.Array.Empty<string>());
                    if (GUILayout.Button(ids + "  |  " + option.Summary + "  |  Guide us", GUILayout.Height(36)))
                    {
                        if (controller.ChooseOption(candidateRequest, group.Select(s => s.seatId).ToArray())) open = false;
                        else note = "Seats changed or another request is pending. Compare again.";
                    }
                }
                GUILayout.Space(12);
                GUILayout.Label("SEAT DETAILS (also click a seat marker on the map)");
                var seats = controller.InspectSeats();
                int index = System.Array.FindIndex(seats, s => s.seatId == selectedSeat);
                index = GUILayout.SelectionGrid(index, seats.Select(s => s.seatId).ToArray(), 14);
                if (index >= 0 && index < seats.Length)
                {
                    var seat = seats[index]; selectedSeat = seat.seatId;
                    GUILayout.Label(seat.seatId + " | " + seat.zone + " | " + seat.availability +
                        (controller.IsGroupSeat(seat.seatId) ? " (your group)" : "") +
                        " | Power: " + seat.power + " | Quiet: " + seat.quiet + " | Accessible: " + seat.accessible);
                    GUILayout.Label("Noise: " + seat.noiseLevel + " | Same desk: " + string.Join(", ", seat.adjacentSeatIds));
                }
                if (GUILayout.Button("Close", GUILayout.Height(30))) open = false;
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            GUI.matrix = old;
            GUI.skin = oldSkin;
        }
    }
}
