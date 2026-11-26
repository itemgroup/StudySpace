using System;

namespace StudySpace
{
    public enum SeatAvailability { Available, Reserved, Seated, Leaving }

    [Serializable]
    public class SeatState
    {
        public string seatId;
        public bool occupied;
        public SeatAvailability availability;
        public bool quiet;
        public bool power;
        public bool accessible;
        public string zone;
        public float distance;
        public int noiseLevel;
        public string[] nearbyActivities;
        public string[] adjacentSeatIds;
    }

    [Serializable]
    public class RouteState
    {
        public string routeId;
        public bool blocked;
        public string[] destinationSeatIds;
    }

    [Serializable]
    public class InteractionTurn
    {
        public string userText;
        public string action;
        public string[] selectedSeats;
        public string systemMessage;
    }

    [Serializable]
    public class DecisionRequest
    {
        public string[] selected_candidate;
        public string user_request;
        public string player_position;
        public string librarian_position;
        public SeatRequirements hard_requirements;
        public string[] soft_preferences;
        public SeatOption[] candidate_options;
        public int seat_revision;
        public WorldChange world_event;
        public SeatState[] seats;
        public RouteState[] routes;
        public InteractionTurn[] interaction_history;
        public string[] Preferences => soft_preferences ??
            (hard_requirements ?? SeatRequirements.FromRequest(user_request)).Preferred;
    }

    [Serializable]
    public sealed class SeatOption
    {
        public string[] seat_ids;
        public string zone;
        public int quiet_seats;
        public int power_seats;
        public int accessible_seats;
        public int peak_noise;
        public float average_aisle_distance;
        public string[] matched_preferences;
        public string[] unmet_preferences;

        public string Summary => $"{power_seats}/{seat_ids.Length} with power  ·  {quiet_seats}/{seat_ids.Length} quiet";
    }

    [Serializable]
    public class WorldChange
    {
        public string type;
        public string previous_target;
        public bool occupied;
        public string Summary
        {
            get
            {
                switch (type)
                {
                    case "seat_released": return previous_target + " released";
                    case "wait_renewed": return "Waiting resumed";
                    case "candidate_changed": return "Recommendation changed";
                    case "relocation_requested": return "Your group requested different seats";
                    default: return previous_target + " occupied";
                }
            }
        }
    }

    [Serializable]
    public class LLMDecision
    {
        public string action;
        public string[] seat_ids;
        public string message;
        public string reason;
        public bool hard_requirements_met;
        public string[] matched_preferences;
        public string[] unmet_preferences;
    }

    [Serializable]
    public class DeepSeekMessage
    {
        public string role;
        public string content;
    }

    [Serializable]
    public class DeepSeekFormat
    {
        public string type = "json_object";
    }

    [Serializable]
    public class DeepSeekThinking
    {
        public string type = "disabled";
    }

    [Serializable]
    public class DeepSeekRequest
    {
        public string model = "deepseek-flash";
        public DeepSeekFormat response_format = new DeepSeekFormat();
        public DeepSeekThinking thinking = new DeepSeekThinking();
        public float temperature = 0.2f;
        public int max_tokens = 500;
        public DeepSeekMessage[] messages;
    }

    [Serializable]
    public class DeepSeekChoice
    {
        public DeepSeekMessage message;
    }

    [Serializable]
    public class DeepSeekResponse
    {
        public DeepSeekChoice[] choices;
    }

    public sealed class ValidationResult
    {
        public SeatState[] Seats;
        public bool IsValid;
        public string Message;
        public SeatState Seat;
        public RouteState Route;
    }
}
