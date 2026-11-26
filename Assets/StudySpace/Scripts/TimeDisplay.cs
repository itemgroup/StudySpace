using System;
using UnityEngine;

namespace StudySpace
{
    /// <summary>
    /// Clean OnGUI readout in the top-right of the game viewport:
    /// 24-hour clock + library phase label, no surrounding box.
    /// </summary>
    public sealed class TimeDisplay : MonoBehaviour
    {
        private static GUIStyle labelStyle;
        private static GUIStyle phaseStyle;

        public static TimeDisplay Create()
        {
            var go = new GameObject("TimeDisplay");
            DontDestroyOnLoad(go);
            go.AddComponent<TimeDisplay>();
            return go.GetComponent<TimeDisplay>();
        }

        private void OnGUI()
        {
            if (TimeSystem.Instance == null) return;

            if (labelStyle == null) InitStyles();

            float margin = 14f;
            float w = 180f;
            // Anchor inside the main camera viewport area (left 70% of screen width).
            float leftEdge = Screen.width * 0.70f - w - margin;

            Rect timeRect = new Rect(leftEdge, margin, w, 28f);
            Rect phaseRect = new Rect(leftEdge, margin + 26f, w, 20f);

            GUI.Label(timeRect, DateTime.Now.ToString("HH:mm:ss"), labelStyle);
            GUI.Label(phaseRect, TimeSystem.Instance.CurrentPhase.ToString(), phaseStyle);
        }

        private static void InitStyles()
        {
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.10f, 0.08f, 0.04f) }
            };
            phaseStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.40f, 0.32f, 0.18f) }
            };
        }
    }
}
