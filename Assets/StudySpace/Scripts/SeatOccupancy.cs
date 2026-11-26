using System.Collections.Generic;
using System.Linq;

namespace StudySpace
{
    public sealed class SeatOccupancy
    {
        private sealed class Chair
        {
            public SeatState Seat;
            public string Owner;
            public float Expires;
        }

        private readonly Dictionary<string, Chair> chairs = new Dictionary<string, Chair>();
        public int Revision { get; private set; }

        public void Register(SeatState seat) => chairs.Add(seat.seatId, new Chair { Seat = seat });

        public bool TryReserve(string owner, IReadOnlyList<string> ids, float expires)
        {
            if (string.IsNullOrEmpty(owner) || ids == null || ids.Count == 0 || ids.Distinct().Count() != ids.Count ||
                ids.Any(id => id == null || !chairs.TryGetValue(id, out Chair chair) || chair.Seat.occupied))
                return false;

            foreach (string id in ids)
            {
                Chair chair = chairs[id];
                chair.Owner = owner;
                chair.Expires = expires;
                Change(chair, SeatAvailability.Reserved);
            }
            return true;
        }

        public bool MarkSeated(string owner, string id)
        {
            if (!TryGetOwned(owner, id, out Chair chair) || chair.Seat.availability != SeatAvailability.Reserved)
                return false;
            Change(chair, SeatAvailability.Seated);
            return true;
        }

        public bool BeginLeaving(string owner, string id)
        {
            if (!TryGetOwned(owner, id, out Chair chair)) return false;
            if (chair.Seat.availability != SeatAvailability.Leaving) Change(chair, SeatAvailability.Leaving);
            return true;
        }

        public bool Release(string owner, string id)
        {
            if (!TryGetOwned(owner, id, out Chair chair) || chair.Seat.availability == SeatAvailability.Seated)
                return false;
            ClearChair(chair);
            return true;
        }

        public bool IsOwnedBy(string id, string owner) => TryGetOwned(owner, id, out _);
        public bool HasOwner(string owner) => chairs.Values.Any(chair => chair.Owner == owner);

        public string[] OwnedBy(string owner) => chairs.Values
            .Where(chair => chair.Owner == owner).Select(chair => chair.Seat.seatId).ToArray();

        public bool HasExpiredReservation(string owner, float now) => chairs.Values.Any(chair =>
            chair.Owner == owner && chair.Seat.availability == SeatAvailability.Reserved && now >= chair.Expires);

        // Reset is called after the scene removes the actors, so no chair exit animation is pending.
        public void ResetOwner(string owner)
        {
            foreach (Chair chair in chairs.Values.Where(chair => chair.Owner == owner)) ClearChair(chair);
        }

        private bool TryGetOwned(string owner, string id, out Chair chair)
        {
            chair = null;
            return owner != null && id != null && chairs.TryGetValue(id, out chair) && chair.Owner == owner;
        }

        private void ClearChair(Chair chair)
        {
            chair.Owner = null;
            chair.Expires = 0;
            Change(chair, SeatAvailability.Available);
        }

        private void Change(Chair chair, SeatAvailability availability)
        {
            chair.Seat.availability = availability;
            chair.Seat.occupied = availability != SeatAvailability.Available;
            Revision++;
        }
    }
}
