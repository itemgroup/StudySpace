using System;
using UnityEngine;

namespace StudySpace
{
    /// <summary>
    /// Reads the system clock and exposes derived values (day phase,
    /// ambient tint, dialogue snippets, student spawn rate) that other
    /// modules consume. No game-time dilation -- everything is wall-clock.
    /// </summary>
    public sealed class TimeSystem : MonoBehaviour
    {
        public enum Phase { Dawn, Morning, Midday, Afternoon, Dusk, Night }

        private static readonly Color DawnTint     = new Color(0.99f, 0.82f, 0.70f);
        private static readonly Color MorningTint  = new Color(1.00f, 0.93f, 0.82f);
        private static readonly Color MiddayTint   = new Color(0.98f, 0.96f, 0.88f);
        private static readonly Color AfterTint    = new Color(0.95f, 0.82f, 0.70f);
        private static readonly Color DuskTint     = new Color(0.72f, 0.62f, 0.78f);
        private static readonly Color NightTint    = new Color(0.22f, 0.24f, 0.40f);

        private Phase currentPhase;
        private Color currentTint;

        public static TimeSystem Instance { get; private set; }

        public DateTime Now { get; private set; }
        public int Hour => Now.Hour;
        public int Minute => Now.Minute;
        public Phase CurrentPhase => currentPhase;
        public Color AmbientTint => currentTint;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Initialize immediately -- no fade on the very first frame.
            Now = DateTime.Now;
            currentPhase = ComputePhase(Now);
            currentTint = TintFor(currentPhase);
        }

        private void Update()
        {
            // Query DateTime.Now every frame -- cheap and accurate.
            DateTime now = DateTime.Now;
            if (now == Now) return;
            Now = now;

            Phase nextPhase = ComputePhase(now);
            if (nextPhase == currentPhase)
            {
                // Within the same phase, smoothly drift toward the tint
                // in case the target color was overridden earlier.
                currentTint = Color.Lerp(currentTint, TintFor(nextPhase),
                    Mathf.Clamp01(Time.deltaTime * 1.0f));
            }
            else
            {
                // Snap to new phase's tint immediately -- transitions happen
                // at discrete clock boundaries (e.g. 11:00 midday starts).
                currentPhase = nextPhase;
                currentTint = TintFor(nextPhase);
            }
        }

        // -----------------------------------------------------------------
        // Student population timing
        // -----------------------------------------------------------------

        /// <summary>Random range for seconds between independent student arrivals.</summary>
        public Vector2 StudentSpawnInterval
        {
            get
            {
                switch (currentPhase)
                {
                    case Phase.Dawn:     return new Vector2(25f, 40f);
                    case Phase.Morning:  return new Vector2(10f, 18f);
                    case Phase.Midday:   return new Vector2( 6f, 14f); // busiest
                    case Phase.Afternoon:return new Vector2( 8f, 16f);
                    case Phase.Dusk:     return new Vector2(15f, 28f);
                    case Phase.Night:    return new Vector2(30f, 60f);
                    default:             return new Vector2(12f, 22f);
                }
            }
        }

        /// <summary>How long an autonomous student typically stays once seated.</summary>
        public Vector2 StudentStaySeconds
        {
            get
            {
                switch (currentPhase)
                {
                    case Phase.Dawn:     return new Vector2(50f, 100f);
                    case Phase.Morning:  return new Vector2(60f, 120f);
                    case Phase.Midday:   return new Vector2(45f,  90f); // quick lunchtime study
                    case Phase.Afternoon:return new Vector2(60f, 120f);
                    case Phase.Dusk:     return new Vector2(50f, 100f);
                    case Phase.Night:    return new Vector2(30f,  70f); // late-casual
                    default:             return new Vector2(60f, 120f);
                }
            }
        }

        // -----------------------------------------------------------------
        // English dialogue snippets
        // -----------------------------------------------------------------

        public string LibrarianGreeting
        {
            get
            {
                switch (currentPhase)
                {
                    case Phase.Dawn:     return "Good morning -- here so early!";
                    case Phase.Morning:  return "Good morning, welcome to the library.";
                    case Phase.Midday:   return "Good afternoon -- would you like a quiet spot?";
                    case Phase.Afternoon:return "Hi there, where would you like to sit?";
                    case Phase.Dusk:     return "It's getting late -- the windowside seats have nice light.";
                    case Phase.Night:    return "Good evening, the night-study area is just over there.";
                    default:             return "Hi there!";
                }
            }
        }

        public string LibrarianSeatFound
        {
            get
            {
                switch (currentPhase)
                {
                    case Phase.Dawn:     return "Follow me, it's still quiet at this hour.";
                    case Phase.Morning:  return "This area is less crowded in the morning.";
                    case Phase.Midday:   return "Right this way.";
                    case Phase.Afternoon:return "Follow me.";
                    case Phase.Dusk:     return "The sunset light is nice at this table.";
                    case Phase.Night:    return "This spot is open all evening.";
                    default:             return "Follow me, please.";
                }
            }
        }

        public string LibrarianSeatTaken
        {
            get
            {
                switch (currentPhase)
                {
                    case Phase.Midday:
                    case Phase.Afternoon: return "Sorry, that one just got taken. I'll find you another.";
                    case Phase.Night:     return "No problem, let me pick a different spot.";
                    default:              return "Let me find you another seat.";
                }
            }
        }

        public string LibrarianWait
        {
            get
            {
                switch (currentPhase)
                {
                    case Phase.Midday:   return "It's crowded at midday. I'll watch for a table.";
                    case Phase.Night:    return "It's quiet now -- shouldn't take long.";
                    default:             return "Give me a moment, I'll check again soon.";
                }
            }
        }

        // -----------------------------------------------------------------
        // Internals
        // -----------------------------------------------------------------

        private static Phase ComputePhase(DateTime t)
        {
            int h = t.Hour;
            if (h >= 5 && h < 8)   return Phase.Dawn;
            if (h >= 8 && h < 11)  return Phase.Morning;
            if (h >= 11 && h < 14) return Phase.Midday;
            if (h >= 14 && h < 17) return Phase.Afternoon;
            if (h >= 17 && h < 19) return Phase.Dusk;
            return Phase.Night;
        }

        private static Color TintFor(Phase p)
        {
            switch (p)
            {
                case Phase.Dawn:     return DawnTint;
                case Phase.Morning:  return MorningTint;
                case Phase.Midday:   return MiddayTint;
                case Phase.Afternoon:return AfterTint;
                case Phase.Dusk:     return DuskTint;
                case Phase.Night:    return NightTint;
                default:             return MorningTint;
            }
        }
    }
}
