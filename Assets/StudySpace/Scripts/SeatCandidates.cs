using System;
using System.Collections.Generic;
using System.Linq;

namespace StudySpace
{
    public static class SeatCandidates
    {
        // Each consecutive block of four chairs belongs to one desk in LibraryLayout.
        public static void AssignAdjacency(IList<SeatState> seats)
        {
            foreach (var seat in seats)
            {
                int desk = DeskIndex(seat.seatId);
                seat.adjacentSeatIds = seats.Where(other => other != seat &&
                    DeskIndex(other.seatId) == desk).Select(other => other.seatId).ToArray();
            }
        }

        public static int DeskIndex(string seatId) => (int.Parse(seatId.Substring(1)) - 1) / 4;

        public static bool Together(SeatState[] seats) => seats.All(a => seats.All(b => a == b ||
            (a.adjacentSeatIds ?? Array.Empty<string>()).Contains(b.seatId)));

        public static List<SeatState[]> Find(DecisionRequest request, int limit = 3)
        {
            var requirements = request.hard_requirements ?? SeatRequirements.FromRequest(request.user_request);
            var result = new List<SeatState[]>();
            if (requirements.groupSize < 1 || requirements.groupSize > 4) return result;
            string[] preferences = request.Preferences;
            var eligible = request.seats.Where(s => Fits(s, requirements, request.routes)).ToArray();
            Search(eligible, requirements.groupSize, 0, new List<SeatState>(), result);
            return result.Where(group => (requirements.requestedSeatIds ?? Array.Empty<string>()).All(id => group.Any(seat => seat.seatId == id)))
                .OrderByDescending(group => preferences.Sum(preference => group.Count(seat => Matches(seat, preference))))
                .ThenBy(group => group.Average(seat => seat.distance))
                .ThenBy(group => string.Join(",", group.Select(seat => seat.seatId))).Take(limit).ToList();
        }

        public static SeatOption[] Shortlist(DecisionRequest request) => Find(request, int.MaxValue)
            .GroupBy(group => DeskIndex(group[0].seatId)).Take(3)
            .Select(desk => Describe(desk.First(), request.Preferences)).ToArray();

        public static int LargestTable(IEnumerable<SeatState> seats, Func<SeatState, bool> eligible) =>
            seats.GroupBy(seat => DeskIndex(seat.seatId))
                .Select(desk => desk.Count(eligible)).DefaultIfEmpty(0).Max();

        public static bool Fits(SeatState seat, SeatRequirements requirements, IEnumerable<RouteState> routes) =>
            !seat.occupied && !(requirements.excludedSeatIds ?? Array.Empty<string>()).Contains(seat.seatId) && requirements.MissingFrom(seat).Length == 0 &&
            routes.Any(route => !route.blocked && route.destinationSeatIds.Contains(seat.seatId));

        public static SeatOption Describe(SeatState[] seats, string[] preferences)
        {
            string[] matched = preferences.Where(preference => seats.All(seat => Matches(seat, preference))).ToArray();
            return new SeatOption
            {
                seat_ids = seats.Select(seat => seat.seatId).ToArray(),
                zone = seats[0].zone,
                quiet_seats = seats.Count(seat => Matches(seat, "quiet")),
                power_seats = seats.Count(seat => seat.power),
                accessible_seats = seats.Count(seat => seat.accessible),
                peak_noise = seats.Max(seat => seat.noiseLevel),
                average_aisle_distance = seats.Average(seat => seat.distance),
                matched_preferences = matched,
                unmet_preferences = preferences.Except(matched).ToArray()
            };
        }

        private static bool Matches(SeatState seat, string preference)
        {
            switch (preference)
            {
                case "quiet": return seat.quiet && seat.noiseLevel < 2;
                case "power": return seat.power;
                case "accessibility": return seat.accessible;
                default: return false;
            }
        }

        private static void Search(SeatState[] seats, int size, int start, List<SeatState> current, List<SeatState[]> result)
        {
            if (current.Count == size) { result.Add(current.ToArray()); return; }
            for (int i = start; i < seats.Length; i++)
            {
                current.Add(seats[i]);
                if (Together(current.ToArray())) Search(seats, size, i + 1, current, result);
                current.RemoveAt(current.Count - 1);
            }
        }
    }
}
