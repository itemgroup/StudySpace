using System.Linq;

namespace StudySpace
{
    public static class DecisionEngine
    {
        public static ValidationResult Validate(LLMDecision decision, DecisionRequest request)
            => Validate(decision, request, request.seats, request.routes);

        public static ValidationResult Validate(LLMDecision decision, DecisionRequest request,
            System.Collections.Generic.IEnumerable<SeatState> liveSeats,
            System.Collections.Generic.IEnumerable<RouteState> liveRoutes)
        {
            if (decision == null) return Invalid("Decision was null.");
            string action = (decision.action ?? string.Empty).ToUpperInvariant();
            if (action != "GUIDE" && action != "REROUTE" && action != "ASK" && action != "WAIT")
                return Invalid("Action is not allowed.");
            if (action == "ASK" || action == "WAIT")
                return decision.seat_ids == null || decision.seat_ids.Length == 0
                    ? new ValidationResult { IsValid = true, Message = "Non-movement action accepted." }
                    : Invalid("ASK and WAIT cannot specify a target seat.");
            SeatRequirements requirements = request.hard_requirements ?? SeatRequirements.FromRequest(request.user_request);
            if (decision.seat_ids == null || decision.seat_ids.Length != requirements.groupSize ||
                decision.seat_ids.Distinct().Count() != requirements.groupSize || requirements.groupSize < 1 || requirements.groupSize > 4)
                return Invalid("Select exactly one distinct seat per person (1-4 people).");
            var selected = decision.seat_ids.Select(id => liveSeats.FirstOrDefault(s => s.seatId == id)).ToArray();
            if (!(requirements.requestedSeatIds ?? System.Array.Empty<string>()).All(decision.seat_ids.Contains))
                return Invalid("The selection does not include the user's requested seats.");
            if ((requirements.excludedSeatIds ?? System.Array.Empty<string>()).Any(decision.seat_ids.Contains))
                return Invalid("The selection contains a seat rejected by the user.");
            if (selected.Any(s => s == null || s.occupied)) return Invalid("A selected seat is unknown or occupied.");
            if (!SeatCandidates.Together(selected)) return Invalid("Group seats must share the same desk.");
            foreach (var member in selected)
            {
                if (requirements.MissingFrom(member).Length > 0) return Invalid("Seat does not meet hard requirements: " + string.Join(", ", requirements.MissingFrom(member)) + ".");
                if (!liveRoutes.Any(r => !r.blocked && r.destinationSeatIds.Contains(member.seatId))) return Invalid("A group seat is unreachable.");
            }
            if (request.candidate_options != null && !request.candidate_options.Any(option => option.seat_ids != null &&
                option.seat_ids.Length == decision.seat_ids.Length && option.seat_ids.All(decision.seat_ids.Contains)))
                return Invalid("Choose one of the supplied candidate groups.");
            SeatState seat = selected[0];
            RouteState route = liveRoutes.FirstOrDefault(r => !r.blocked && r.destinationSeatIds.Contains(seat.seatId));
            if (route == null) return Invalid("No valid route reaches the selected seat.");
            if (!decision.hard_requirements_met) return Invalid("The model reported unmet hard requirements.");
            return new ValidationResult { IsValid = true, Message = "Seat, local requirements and route availability verified.", Seat = seat, Seats = selected, Route = route };
        }

        private static ValidationResult Invalid(string message) => new ValidationResult { IsValid = false, Message = message };
    }
}

