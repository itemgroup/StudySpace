using System;
using System.Collections.Generic;
using UnityEngine;

namespace StudySpace
{
    // Coordinates follow the illustrated floor plan. Furniture includes a 0.18 m body clearance.
    public sealed class AisleNavigation
    {
        private const float Step = 0.25f;
        private const int Columns = 61;
        private const int Rows = 34;
        private static readonly Vector2 Origin = new Vector2(-7.5f, -4.25f);
        private readonly bool[] walkable = new bool[Columns * Rows];
        private readonly Rect[] furniture = LibraryLayout.Furniture;

        public AisleNavigation()
        {
            for (int index = 0; index < walkable.Length; index++)
                walkable[index] = IsWalkable(Position(index));
        }

        public bool IsWalkable(Vector2 point)
        {
            if (point.x < -7.5f || point.x > 7.5f || point.y > 4f || point.y < -4.25f)
                return false;
            if (point.y < -3.04f && (point.x < -0.25f || point.x > 0.25f))
                return false;
            foreach (Rect obstacle in furniture)
                if (obstacle.Contains(point)) return false;
            return true;
        }

        public bool SegmentIsWalkable(Vector2 from, Vector2 to)
        {
            int samples = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / 0.08f));
            for (int index = 0; index <= samples; index++)
                if (!IsWalkable(Vector2.Lerp(from, to, (float)index / samples))) return false;
            return true;
        }

        public List<Vector2> FindPath(Vector2 start, Vector2 seat)
        {
            return Search(start, seat, false);
        }

        public List<Vector2> FindPath(Vector2 start, SeatLocation seat) => FindExactPath(start, seat.Approach);

        public List<Vector2> FindExactPath(Vector2 start, Vector2 destination)
        {
            List<Vector2> path = Search(start, destination, true);
            if (path.Count > 0 && (path[path.Count - 1] - destination).sqrMagnitude > 0.0001f)
                path.Add(destination);
            return path;
        }

        public Vector2 ChairTurn(SeatLocation seat)
        {
            // Step sideways while still in the aisle, before entering the chair's clearance.
            Vector2 sideStep = seat.Approach + seat.AccessSide * 0.25f;
            return SegmentIsWalkable(seat.Approach, sideStep) ? sideStep : seat.Approach;
        }

        private List<Vector2> Search(Vector2 start, Vector2 destinationPosition, bool exactApproach)
        {
            int source = NearestNode(start, true);
            int destination = NearestNode(destinationPosition, exactApproach);
            if (source < 0 || destination < 0) return new List<Vector2>();
            var costs = new float[walkable.Length];
            var previous = new int[walkable.Length];
            var visited = new bool[walkable.Length];
            for (int index = 0; index < costs.Length; index++)
            {
                costs[index] = float.PositiveInfinity;
                previous[index] = -1;
            }
            costs[source] = 0;
            var open = new List<int> { source };
            while (open.Count > 0)
            {
                int current = open[0];
                foreach (int candidate in open)
                    if (costs[candidate] + Heuristic(candidate, destination) <
                        costs[current] + Heuristic(current, destination)) current = candidate;
                open.Remove(current);
                if (current == destination) return Reconstruct(start, current, previous);
                visited[current] = true;
                foreach (int next in Neighbours(current))
                {
                    if (!walkable[next] || visited[next]) continue;
                    float cost = costs[current] + Step;
                    if (cost >= costs[next]) continue;
                    previous[next] = current;
                    costs[next] = cost;
                    if (!open.Contains(next)) open.Add(next);
                }
            }
            return new List<Vector2>();
        }

        public static float Length(IReadOnlyList<Vector2> path)
        {
            float length = 0;
            for (int index = 1; index < path.Count; index++)
                length += Vector2.Distance(path[index - 1], path[index]);
            return length;
        }

        private int NearestNode(Vector2 point, bool requireConnection)
        {
            int nearest = -1;
            float bestDistance = float.PositiveInfinity;
            for (int index = 0; index < walkable.Length; index++)
            {
                if (!walkable[index]) continue;
                Vector2 position = Position(index);
                float distance = (point - position).sqrMagnitude;
                // Keep the guide beside the seat badge, with room for the seated student's model.
                if (!requireConnection && distance < 0.60f * 0.60f) continue;
                if (distance >= bestDistance) continue;
                if (requireConnection && !SegmentIsWalkable(point, position)) continue;
                nearest = index;
                bestDistance = distance;
            }
            return nearest;
        }

        private static IEnumerable<int> Neighbours(int index)
        {
            if (index % Columns > 0) yield return index - 1;
            if (index % Columns < Columns - 1) yield return index + 1;
            if (index >= Columns) yield return index - Columns;
            if (index < Columns * (Rows - 1)) yield return index + Columns;
        }

        private static Vector2 Position(int index) =>
            Origin + new Vector2(index % Columns * Step, index / Columns * Step);

        private static float Heuristic(int from, int to) =>
            (Math.Abs(from % Columns - to % Columns) + Math.Abs(from / Columns - to / Columns)) * Step;

        private static List<Vector2> Reconstruct(Vector2 start, int current, int[] previous)
        {
            var path = new List<Vector2>();
            while (current >= 0)
            {
                path.Add(Position(current));
                current = previous[current];
            }
            path.Reverse();
            // Remove collinear grid points while retaining every corner around furniture.
            for (int index = path.Count - 2; index > 0; index--)
                if ((path[index] - path[index - 1]).normalized == (path[index + 1] - path[index]).normalized)
                    path.RemoveAt(index);
            if ((path[0] - start).sqrMagnitude > 0.0001f) path.Insert(0, start);
            return path;
        }
    }
}
