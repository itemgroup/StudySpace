using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace StudySpace
{
    public sealed class StudySpaceParty : MonoBehaviour
    {
        private readonly List<StudySpaceCharacter> members = new List<StudySpaceCharacter>();
        private readonly HashSet<StudySpaceCharacter> aisleWalkers = new HashSet<StudySpaceCharacter>();
        private IReadOnlyDictionary<string, SeatLocation> locations;
        private AisleNavigation navigation;
        private string[] assignedSeats = System.Array.Empty<string>();
        private int travelling;
        public int GroupNumber { get; set; }

        public IReadOnlyList<StudySpaceCharacter> Members => members;
        public int Count => members.Count;
        public int SeatedCount => members.Count(member => member.SeatedSeatId != null);
        public bool IsMoving => travelling > 0;
        public event System.Action Arrived;
        public event System.Action Departed;
        public event System.Action<string> MemberSeated;
        public event System.Action<string> MemberClearedChair;

        public void Initialize(IReadOnlyDictionary<string, SeatLocation> layout, AisleNavigation aisles)
        {
            locations = layout;
            navigation = aisles;
        }

        public void StopAndWait(bool keepSeated = false)
        {
            CancelMovement();
            foreach (StudySpaceCharacter member in members)
            {
                if (member.LocalChair == null || (keepSeated && member.SeatedSeatId != null)) continue;
                travelling++;
                StartCoroutine(Withdraw(member));
            }
        }

        private void CancelMovement()
        {
            StopAllCoroutines();
            travelling = 0;
            aisleWalkers.Clear();
            assignedSeats = System.Array.Empty<string>();
            foreach (StudySpaceCharacter member in members) member.Pause();
        }

        private IEnumerator Withdraw(StudySpaceCharacter member)
        {
            yield return ClearChair(member);
            travelling--;
        }

        private IEnumerator ClearChair(StudySpaceCharacter member)
        {
            string id = member.LocalChair?.Id;
            if (id == null) yield break;
            yield return member.LeaveChair(navigation);
            MemberClearedChair?.Invoke(id);
        }

        public void Plan(int count, string[] targets)
        {
            CancelMovement();
            if (count < 1 || count > 4)
            {
                Clear();
                return;
            }
            ResizeMembers(count);
            assignedSeats = targets ?? System.Array.Empty<string>();
            if (assignedSeats.Length != count)
            {
                StopAndWait();
                return;
            }
            travelling = count;
            for (int index = 0; index < count; index++)
                StartCoroutine(GoToSeat(members[index], locations[assignedSeats[index]], index));
        }

        // Spawn the visitors inside the doorway and walk them up the aisle to
        // queue in front of the reception counter. Call IsMoving to know when done.
        public void GatherAtCounter(int count)
        {
            CancelMovement();
            if (count < 1 || count > 4) return;
            ResizeMembers(count, fromDoor: true);
            travelling = count;
            for (int index = 0; index < count; index++)
                StartCoroutine(WalkToCounter(members[index], index, count));
        }

        private void ResizeMembers(int count, bool fromDoor = false)
        {
            while (members.Count > count)
            {
                int last = members.Count - 1;
                Destroy(members[last].gameObject);
                members.RemoveAt(last);
            }
            while (members.Count < count)
            {
                int index = members.Count;
                Vector2 start = fromDoor ? LibraryLayout.DoorEntrySpot(index) : LibraryLayout.WaitingSpot(index);
                var member = StudySpaceCharacter.Create("Group " + GroupNumber + " Visitor " + (index + 1), start,
                    new Color(0.14f + index * 0.05f, 0.42f, 0.66f), false, "studying");
                member.Stand(Vector2.up);
                members.Add(member);
            }
        }

        private IEnumerator WalkToCounter(StudySpaceCharacter member, int order, int count)
        {
            yield return new WaitForSeconds(0.35f + order * 0.30f);
            if (member.LocalChair != null) yield return ClearChair(member);
            Vector2 spot = LibraryLayout.CounterQueueSpot(order, count);
            List<Vector2> path = navigation.FindExactPath(member.transform.position, spot);
            if (path.Count > 0)
            {
                aisleWalkers.Add(member);
                yield return member.WalkAlong(path, 1.55f, next => HasSpaceAhead(member, order, next));
                aisleWalkers.Remove(member);
            }
            member.Stand(Vector2.up); // face the counter
            travelling--;
        }

        private IEnumerator GoToSeat(StudySpaceCharacter member, SeatLocation seat, int order)
        {
            if (member.LocalChair != null) yield return ClearChair(member);
            yield return new WaitForSeconds(0.95f + order * 0.38f);
            List<Vector2> path = navigation.FindPath(member.transform.position, seat);
            if (path.Count > 0)
            {
                aisleWalkers.Add(member);
                yield return member.WalkAlong(path, 1.50f, next => HasSpaceAhead(member, order, next));
                aisleWalkers.Remove(member);
                yield return member.TakeSeat(seat, navigation);
                MemberSeated?.Invoke(seat.Id);
            }
            travelling--;
            if (travelling == 0 && SeatedCount == Count) Arrived?.Invoke();
        }

        public void LeaveLibrary()
        {
            CancelMovement();
            if (members.Count == 0)
            {
                Departed?.Invoke();
                return;
            }
            travelling = members.Count;
            for (int index = 0; index < members.Count; index++)
                StartCoroutine(WalkOut(members[index], index));
        }

        private IEnumerator WalkOut(StudySpaceCharacter member, int order)
        {
            yield return new WaitForSeconds(order * 0.3f);
            if (member.LocalChair != null) yield return ClearChair(member);
            var path = navigation.FindExactPath(member.transform.position, LibraryLayout.Entrance);
            aisleWalkers.Add(member);
            yield return member.WalkAlong(path, 1.5f, next => HasSpaceAhead(member, order, next));
            aisleWalkers.Remove(member);
            Destroy(member.gameObject);
            travelling--;
            if (travelling != 0) yield break;
            members.Clear();
            Departed?.Invoke();
        }

        private bool HasSpaceAhead(StudySpaceCharacter member, int order, Vector2 next)
        {
            const float spacingSquared = 0.40f * 0.40f;
            for (int index = 0; index < order; index++)
            {
                StudySpaceCharacter leader = members[index];
                if (!aisleWalkers.Contains(leader)) continue;
                Vector2 position = leader.transform.position;
                float after = (next - position).sqrMagnitude;
                if (after < spacingSquared && after < ((Vector2)member.transform.position - position).sqrMagnitude)
                    return false;
            }
            return true;
        }

        public void Clear()
        {
            CancelMovement();
            foreach (StudySpaceCharacter member in members)
                if (member != null) Destroy(member.gameObject);
            members.Clear();
        }

        private void OnDestroy()
        {
            StopAllCoroutines();
            foreach (StudySpaceCharacter member in members)
                if (member != null) Destroy(member.gameObject);
        }
    }
}
