using System.Collections.Generic;
using System.Text;

namespace StudySpace
{
    public sealed class InteractionTrace
    {
        private const int RetainedTurns = 8;
        private readonly List<TraceTurn> turns = new List<TraceTurn>();
        private int sequence;
        public int Count => turns.Count;
        public IReadOnlyList<TraceTurn> Turns => turns;
        public int SelectedIndex { get; private set; } = -1;
        public TraceTurn Selected => SelectedIndex >= 0 ? turns[SelectedIndex] : null;

        public TraceTurn Begin(string request, string constraints, string worldEvent, string modelInput)
        {
            var turn = new TraceTurn(++sequence, request, constraints, worldEvent, modelInput);
            turns.Add(turn);
            if (turns.Count > RetainedTurns) turns.RemoveAt(0);
            SelectedIndex = turns.Count - 1;
            return turn;
        }

        public void SelectRelative(int offset)
        {
            if (turns.Count > 0)
                SelectedIndex = System.Math.Max(0, System.Math.Min(turns.Count - 1, SelectedIndex + offset));
        }

        public void Select(int index)
        {
            if (index >= 0 && index < turns.Count) SelectedIndex = index;
        }

        public void Clear()
        {
            turns.Clear();
            SelectedIndex = -1;
            sequence = 0;
        }
    }

    public sealed class TraceTurn
    {
        public int Number { get; }
        public string Request { get; }
        public string Constraints { get; }
        public string WorldEvent { get; }
        public string ModelInput { get; }
        public string RawOutput { get; set; }
        public string Validation { get; set; }
        public string Action { get; set; }
        public string State { get; set; }
        public string DecisionAction { get; set; }
        public string TargetSeat { get; set; }
        public string DecisionMessage { get; set; }
        public string EventLabel { get; set; }
        public string Preferences { get; set; }
        public string DecisionEvidence { get; set; }
        private readonly List<string> sceneEvents = new List<string>();
        public string Route { get; set; }
        public string ResponseSource { get; set; }

        public void AddSceneEvent(string message)
        {
            if (sceneEvents.Count == 16) sceneEvents.RemoveAt(0);
            sceneEvents.Add(message);
        }

        public TraceTurn(int number, string request, string constraints, string worldEvent, string modelInput)
        {
            Number = number;
            Request = request;
            Constraints = constraints;
            WorldEvent = worldEvent;
            ModelInput = modelInput;
        }

        public string Details()
        {
            var text = new StringBuilder();
            text.AppendLine("RESPONSE SOURCE").AppendLine(ResponseSource ?? "DeepSeek")
                .AppendLine().AppendLine("USER REQUEST").AppendLine(Request)
                .AppendLine().AppendLine("HARD REQUIREMENTS").AppendLine(Constraints)
                .AppendLine().AppendLine("SOFT PREFERENCES").AppendLine(Preferences ?? "None")
                .AppendLine().AppendLine("WORLD EVENT").AppendLine(string.IsNullOrEmpty(WorldEvent) ? "User request" : WorldEvent)
                .AppendLine().AppendLine("RAW MODEL OUTPUT").AppendLine(RawOutput ?? "(no model response)")
                .AppendLine().AppendLine("VALIDATION").AppendLine(Validation ?? "(pending)")
                .AppendLine().AppendLine("CHOSEN SEATS").AppendLine(DecisionEvidence ?? "(none)")
                .AppendLine().AppendLine("ACTION").AppendLine(Action ?? "(none)")
                .AppendLine().AppendLine("WORLD STATE").AppendLine(State ?? "(unchanged)")
                .AppendLine().AppendLine("SEAT EVENTS").AppendLine(sceneEvents.Count == 0 ? "(none)" : string.Join("\n", sceneEvents))
                .AppendLine().AppendLine("AISLE ROUTE").AppendLine(Route ?? "(no route)")
                .AppendLine().AppendLine("MODEL INPUT").AppendLine(ModelInput ?? "(not sent)");
            return text.ToString();
        }
    }
}
