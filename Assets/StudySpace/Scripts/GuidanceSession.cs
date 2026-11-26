using System.Collections.Generic;
using System.Linq;

namespace StudySpace
{
    public sealed class GuidanceSession
    {
        private readonly List<InteractionTurn> history = new List<InteractionTurn>();
        private SeatRequirements requirements = new SeatRequirements();
        private string currentRequest;
        private sealed class SavedSession
        {
            public SeatRequirements Requirements;
            public string Request;
            public string Target;
            public bool Waiting;
            public InteractionTurn[] History;
        }
        private SavedSession beforeRelocation;

        public string TargetSeat { get; private set; }
        public bool WaitingForSeats { get; private set; }
        public SeatRequirements Requirements => requirements;

        public void BeginRelocation()
        {
            // Keep the confirmed session across all edits and clarifying turns.
            if (beforeRelocation != null) return;
            beforeRelocation = new SavedSession
            {
                Requirements = requirements.Copy(), Request = currentRequest, Target = TargetSeat,
                Waiting = WaitingForSeats, History = history.ToArray()
            };
        }

        public void CommitRelocation() => beforeRelocation = null;

        public void CancelRelocation()
        {
            if (beforeRelocation == null) return;
            requirements = beforeRelocation.Requirements.Copy();
            currentRequest = beforeRelocation.Request;
            TargetSeat = beforeRelocation.Target;
            WaitingForSeats = beforeRelocation.Waiting;
            history.Clear();
            history.AddRange(beforeRelocation.History);
            beforeRelocation = null;
        }

        public DecisionRequest BeginUserTurn(string text, IEnumerable<SeatState> seats,
            IEnumerable<RouteState> routes, string librarianPosition)
        {
            string[] previousSuggestion = history.LastOrDefault(turn => turn.selectedSeats != null && turn.selectedSeats.Length > 0)?.selectedSeats;
            requirements = SeatRequirements.FromRequest(text, requirements);
            if (SeatRequirements.AsksForAnotherSeat(text) && previousSuggestion != null)
                requirements.excludedSeatIds = requirements.excludedSeatIds.Concat(previousSuggestion)
                    .Except(requirements.requestedSeatIds).Distinct().ToArray();
            currentRequest = text;
            TargetSeat = null;
            WaitingForSeats = false;
            return Snapshot(seats, routes, librarianPosition, null);
        }

        public DecisionRequest Retry(IEnumerable<SeatState> seats, IEnumerable<RouteState> routes,
            string librarianPosition, WorldChange change)
        {
            if (currentRequest == null) return null;
            TargetSeat = null;
            return Snapshot(seats, routes, librarianPosition, change);
        }

        public DecisionRequest Current(IEnumerable<SeatState> seats, IEnumerable<RouteState> routes, string librarianPosition) =>
            currentRequest == null ? null : Snapshot(seats, routes, librarianPosition, null);

        public void RecordDecision(DecisionRequest request, LLMDecision decision, ValidationResult result)
        {
            string action = decision.action.ToUpperInvariant();
            TargetSeat = result.Seat?.seatId;
            WaitingForSeats = action == "WAIT";
            history.Add(new InteractionTurn
            {
                userText = request.world_event == null || request.world_event.type == "relocation_requested"
                    ? request.user_request : "World event: " + request.world_event.Summary,
                action = action,
                selectedSeats = TargetSeat == null ? System.Array.Empty<string>() : decision.seat_ids.ToArray(),
                systemMessage = decision.message
            });
            if (history.Count > 4) history.RemoveAt(0);
        }

        public void Reset()
        {
            history.Clear();
            requirements = new SeatRequirements();
            currentRequest = null;
            TargetSeat = null;
            WaitingForSeats = false;
            beforeRelocation = null;
        }

        private DecisionRequest Snapshot(IEnumerable<SeatState> seats, IEnumerable<RouteState> routes,
            string librarianPosition, WorldChange worldEvent) => new DecisionRequest
        {
            user_request = currentRequest,
            player_position = "entrance",
            librarian_position = librarianPosition,
            hard_requirements = requirements,
            soft_preferences = requirements.Preferred,
            world_event = worldEvent,
            seats = seats.Select(seat => new SeatState
            {
                seatId = seat.seatId, occupied = seat.occupied, availability = seat.availability, quiet = seat.quiet, power = seat.power,
                accessible = seat.accessible, zone = seat.zone, distance = seat.distance,
                noiseLevel = seat.noiseLevel, nearbyActivities = seat.nearbyActivities, adjacentSeatIds = seat.adjacentSeatIds
            }).ToArray(),
            routes = routes.Select(route => new RouteState
            {
                routeId = route.routeId, blocked = route.blocked, destinationSeatIds = route.destinationSeatIds
            }).ToArray(),
            interaction_history = history.ToArray()
        };
    }
}

