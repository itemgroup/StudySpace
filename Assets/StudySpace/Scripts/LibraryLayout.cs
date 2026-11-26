using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace StudySpace
{
    public sealed class SeatLocation
    {
        public string Id;
        public Vector2 Position;
        public Vector2 Facing;
        public Vector2 Approach;
        public Vector2 AccessSide;
        public Vector2 ChairEntry => Position - Facing * 0.28f + AccessSide * 0.25f;
        public Vector2 Marker;
        public string Zone;
        public bool Power;
        public bool Accessible;
        public string InitialActivity;
        public int Noise;
        public Color Outfit;
    }

    public static class LibraryLayout
    {
        public const float ImageWidth = 1672;
        public const float ImageHeight = 941;
        public const float WorldWidth = 17.6f;
        public static readonly Vector2 Entrance = new Vector2(0, -4.18f);

        // Reception desk sits at the top-centre of the hall, at the head of the
        // central aisle. Nothing needs to walk past it, so it never blocks the
        // route; the librarian sits behind it facing down the aisle and walks
        // down to meet each group.
        public static readonly Vector2 ReceptionDeskPos   = new Vector2(0f, 3.25f);
        public static readonly Vector2 ReceptionChairPos  = new Vector2(0f, 3.62f);
        public static readonly Vector2 ReceptionDeskSize  = new Vector2(1.20f, 0.35f);

        // Where the librarian stands when walking down to greet at the door.
        public static readonly Vector2 DoorGreetingSpot = new Vector2(0f, -3.25f);

        // Queue positions in front of the counter, spread evenly across its width.
        public static Vector2 CounterQueueSpot(int index, int count)
        {
            float spacing = Mathf.Min(0.26f, 0.92f / Mathf.Max(1, count));
            float x = ReceptionDeskPos.x + (index - (count - 1) * 0.5f) * spacing;
            return new Vector2(x, ReceptionDeskPos.y - 0.62f);
        }

        // Entry positions just inside the main doorway, so a group can be seen
        // walking in before reaching the counter.
        public static Vector2 DoorEntrySpot(int index) => new Vector2(0f, -4.05f + index * 0.30f);

        public static readonly IReadOnlyList<SeatLocation> Seats = CreateSeats();
        public static IEnumerable<string> InitialOccupiedIds => Seats.Where(seat => seat.InitialActivity != null).Select(seat => seat.Id);

        // Surface rectangles reference the original PNG in top-left image coordinates.
        public static readonly Rect[] TableSurfaces =
        {
            new Rect(211, 210, 134, 88), new Rect(414, 210, 134, 88),
            new Rect(211, 537, 134, 89), new Rect(414, 537, 134, 89),
            new Rect(1128, 537, 136, 89), new Rect(1330, 537, 136, 89),
            new Rect(1301, 207, 114, 102)
        };

        // Walking clearance around the same desks, chairs, shelves and entrance.
        public static readonly Rect[] Furniture =
        {
            Rect.MinMaxRect(-6.78f, 1.25f, -4.98f, 3.06f),
            Rect.MinMaxRect(-4.65f, 1.25f, -2.85f, 3.06f),
            Rect.MinMaxRect(-6.78f, -2.14f, -4.98f, -0.20f),
            Rect.MinMaxRect(-4.65f, -2.14f, -2.85f, -0.20f),
            Rect.MinMaxRect(2.86f, -2.14f, 4.72f, -0.20f),
            Rect.MinMaxRect(5.00f, -2.14f, 6.85f, -0.20f),
            Rect.MinMaxRect(-2.29f, -1.94f, -0.95f, 2.68f),
            Rect.MinMaxRect(0.97f, -1.94f, 2.37f, 2.68f),
            Rect.MinMaxRect(2.75f, 0.88f, 3.84f, 3.18f),
            Rect.MinMaxRect(4.27f, 1.00f, 6.82f, 3.23f),
            Rect.MinMaxRect(-7.48f, -3.75f, -1.52f, -3.04f),
            Rect.MinMaxRect(1.33f, -3.75f, 7.48f, -3.04f),
            Rect.MinMaxRect(-0.60f, 3.075f, 0.60f, 3.425f) // reception desk at the top-centre of the hall
        };

        public static Vector2 FromPixel(float x, float y) =>
            new Vector2(x - ImageWidth * 0.5f, ImageHeight * 0.5f - y) * (WorldWidth / ImageWidth);

        // A row beside the entrance aisle leaves each visitor visible from above.
        public static Vector2 WaitingSpot(int index) => FromPixel(906 + index * 54, 722);

        private static IReadOnlyList<SeatLocation> CreateSeats()
        {
            var seats = new List<SeatLocation>();
            AddDesk(seats, 251, 306, 214, 313, "Silent", false);
            AddDesk(seats, 454, 510, 214, 313, "Silent", false);
            AddDesk(seats, 251, 306, 541, 639, "Silent", false);
            AddDesk(seats, 454, 510, 541, 639, "Silent", false);
            Vector2 roundCenter = FromPixel(1360, 264);
            AddSeat(seats, 1300, 226, 1210, 150, roundCenter, "Discussion", false);
            AddSeat(seats, 1422, 226, 1495, 150, roundCenter, "Discussion", false);
            AddSeat(seats, 1296, 320, 1210, 405, roundCenter, "Discussion", false);
            AddSeat(seats, 1420, 322, 1495, 405, roundCenter, "Discussion", false);
            AddDesk(seats, 1169, 1227, 541, 639, "Accessible", true);
            AddDesk(seats, 1366, 1422, 541, 639, "Accessible", true);

            // First row of rectangular desks: 3, 2.
            SetActivity(seats, "S1", "studying", 0);
            SetActivity(seats, "S3", "reading", 0);
            SetActivity(seats, "S4", "typing", 1);
            SetActivity(seats, "S6", "reading", 0);
            SetActivity(seats, "S7", "studying", 0);

            // Second row: 1, 0, 2, 2. The round table (S17–S20) starts empty.
            SetActivity(seats, "S12", "typing", 1);
            SetActivity(seats, "S22", "reading", 0);
            SetActivity(seats, "S23", "typing", 1);
            SetActivity(seats, "S26", "typing", 1);
            SetActivity(seats, "S27", "reading", 0);
            return seats;
        }

        private static void AddDesk(List<SeatLocation> seats, float left, float right, float top,
            float bottom, string zone, bool accessible)
        {
            Vector2 center = FromPixel((left + right) * 0.5f, (top + bottom) * 0.5f);
            AddSeat(seats, left, top, left, top - 84, center, zone, accessible);
            AddSeat(seats, right, top, right, top - 84, center, zone, accessible);
            AddSeat(seats, left, bottom, left, bottom + 73, center, zone, accessible);
            AddSeat(seats, right, bottom, right, bottom + 73, center, zone, accessible);
            int first = seats.Count - 4;
            for (int index = 0; index < 4; index++)
            {
                SeatLocation seat = seats[first + index];
                seat.Facing = index < 2 ? Vector2.down : Vector2.up;
                seat.AccessSide = index % 2 == 0 ? Vector2.left : Vector2.right;
            }
        }

        private static void AddSeat(List<SeatLocation> seats, float x, float y, float approachX,
            float approachY, Vector2 tableCenter, string zone, bool accessible)
        {
            Vector2 position = FromPixel(x, y);
            Vector2 approach = FromPixel(approachX, approachY);
            Vector2 facing = (tableCenter - position).normalized;
            var side = new Vector2(-facing.y, facing.x);
            if (Vector2.Dot(approach - position, side) < 0) side = -side;
            bool top = position.y > tableCenter.y;
            seats.Add(new SeatLocation
            {
                Id = "S" + (seats.Count + 1), Position = position,
                Facing = facing,
                Approach = approach,
                AccessSide = side,
                Marker = position + new Vector2(-0.29f, top ? 0.06f : -0.18f),
                Zone = zone, Power = (seats.Count + 1) % 4 != 0, Accessible = accessible,
                Outfit = Color.HSVToRGB((seats.Count * 0.137f + 0.32f) % 1, 0.45f, 0.65f)
            });
        }

        private static void SetActivity(List<SeatLocation> seats, string id, string activity, int noise)
        {
            SeatLocation seat = seats.Single(item => item.Id == id);
            seat.InitialActivity = activity;
            seat.Noise = noise;
        }
    }
}
