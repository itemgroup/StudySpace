using System;
using System.Linq;

namespace StudySpace
{
    // Deterministic local replies exercise the same parser, validation, movement and trace as DeepSeek.
    public static class OfflineSeatDecision
    {
        public static LLMDecision Respond(DecisionRequest request)
        {
            LLMDecision issue = CheckSeatRequest(request);
            if (issue != null) return issue;
            SeatOption candidate;
            if (request.selected_candidate == null)
            {
                candidate = (request.candidate_options ?? SeatCandidates.Shortlist(request)).FirstOrDefault();
            }
            else
            {
                var group = request.selected_candidate.Select(id => request.seats.FirstOrDefault(seat => seat.seatId == id)).ToArray();
                candidate = group.Length > 0 && group.All(seat => seat != null) ? SeatCandidates.Describe(group, request.Preferences) : null;
            }
            if (candidate == null)
                return new LLMDecision { action = "WAIT", seat_ids = Array.Empty<string>(),
                    message = "No reachable same-desk seats meet the requirements. Standing by for a suitable opening.",
                    reason = "No available, reachable seat meets all hard requirements." };
            bool replan = request.world_event != null;
            string prefix = replan ? request.world_event.Summary + ". " : string.Empty;
            var requirements = request.hard_requirements ?? SeatRequirements.FromRequest(request.user_request);
            string reason = (requirements.requestedSeatIds?.Length ?? 0) > 0
                ? "已按你指定的位置选择 " + string.Join("、", candidate.seat_ids) + "，满足当前条件。"
                : !string.IsNullOrEmpty(requirements.requestedZone)
                    ? "已按最新需求选择" + (requirements.requestedZone == "Discussion" ? "讨论区" : requirements.requestedZone == "Silent" ? "安静区" : "无障碍区") +
                        "的 " + string.Join("、", candidate.seat_ids) + "，满足当前条件。"
                : candidate.unmet_preferences.Length > 0
                ? "Requirements met. Preference not fully met: " + string.Join(", ", candidate.unmet_preferences) + "."
                : candidate.matched_preferences.Length > 0
                    ? "Requirements met and preferred " + string.Join(", ", candidate.matched_preferences) + " available for everyone."
                    : "Closest reachable option that meets the group's requirements.";
            return new LLMDecision
            {
                action = replan ? "REROUTE" : "GUIDE",
                seat_ids = candidate.seat_ids,
                message = prefix + reason,
                reason = reason,
                hard_requirements_met = true,
                matched_preferences = candidate.matched_preferences,
                unmet_preferences = candidate.unmet_preferences
            };
        }

        // Resolve explicit seat conflicts locally in both offline and API modes. Never
        // silently substitute an unrelated seat for one the user named.
        public static LLMDecision CheckSeatRequest(DecisionRequest request)
        {
            var requirements = request.hard_requirements ?? SeatRequirements.FromRequest(request.user_request);
            string[] ids = requirements.requestedSeatIds ?? Array.Empty<string>();
            if (ids.Length == 0) return null;
            if (ids.Length > requirements.groupSize)
                return Issue("ASK", "指定的座位数超过当前人数。请明确要哪些座位，或修改人数。");
            var selected = ids.Select(id => request.seats.FirstOrDefault(seat => seat.seatId == id)).ToArray();
            if (selected.Any(seat => seat == null))
                return Issue("ASK", "找不到指定座位 " + string.Join("、", ids.Where((id, index) => selected[index] == null)) + "。当前座位编号为 S1–S28，请修改编号。");
            if (!SeatCandidates.Together(selected))
                return Issue("ASK", "指定座位不在同一张桌子。当前小组需要同桌就座，请选择同桌的座位。");
            foreach (SeatState seat in selected)
            {
                string[] missing = requirements.MissingFrom(seat);
                if (missing.Length > 0)
                {
                    string conditions = string.Join("、", missing.Select(item => item == "quiet" ? "安静" : item == "power" ? "电源" :
                        item.StartsWith("zone ") || item.StartsWith("excluded zone ") ? "区域条件" : item.StartsWith("side ") ? "位置方向" : "无障碍"));
                    return Issue("ASK", seat.seatId + " 不满足当前保留的条件：" + conditions + "。若仍要坐这里，请明确放宽相应条件（例如“不要求安静”）；否则请改选座位。");
                }
                if (seat.occupied)
                    return Issue("WAIT", seat.seatId + " 当前被占用或已预留，将等待它释放。也可以输入其他座位编号，或取消此次搜索。");
                if (!request.routes.Any(route => !route.blocked && route.destinationSeatIds.Contains(seat.seatId)))
                    return Issue("WAIT", seat.seatId + " 当前无法沿过道到达。请改选座位，或等待路线恢复。");
            }
            return null;
        }

        private static LLMDecision Issue(string action, string message) => new LLMDecision
        {
            action = action, seat_ids = Array.Empty<string>(), message = message, reason = message
        };
    }
}


