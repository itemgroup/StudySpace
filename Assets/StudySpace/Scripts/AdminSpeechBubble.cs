using System.Collections;
using UnityEngine;

namespace StudySpace
{
    /// <summary>
    /// Floating speech bubble above the librarian's head.
    /// Fades in/out and auto-destroys itself after the configured duration.
    /// </summary>
    public sealed class AdminSpeechBubble : MonoBehaviour
    {
        private Transform bubbleRoot;
        private SpriteRenderer background;
        private TextMesh label;
        private Coroutine activeRoutine;

        // World-space size of the bubble background.
        private const float BubbleWidth = 2.6f;
        private const float BubbleHeight = 0.72f;
        private const float Padding = 0.18f;
        private const float FadeInSeconds = 0.25f;
        private const float FadeOutSeconds = 0.5f;
        private const float DefaultShowSeconds = 3.2f;

        public static AdminSpeechBubble Show(Transform anchor, string text, float duration = DefaultShowSeconds)
        {
            // Reuse any existing bubble on this anchor so rapid fire calls are replaced, not stacked.
            var existing = anchor != null ? anchor.GetComponentInChildren<AdminSpeechBubble>() : null;
            if (existing != null) Destroy(existing.gameObject);

            var root = new GameObject("SpeechBubble");
            root.transform.SetParent(anchor, false);
            // Slightly above the librarian's head (which is at torso ~0.6m up in the tilt frame).
            root.transform.localPosition = new Vector3(0, 1.35f, 0.05f);
            root.transform.localScale = Vector3.one;
            var bubble = root.AddComponent<AdminSpeechBubble>();
            bubble.Build(text);
            bubble.activeRoutine = bubble.StartCoroutine(bubble.Run(duration));
            return bubble;
        }

        private void Build(string text)
        {
            // Background quad with soft rounded look via a plain white sprite.
            var bgGo = new GameObject("Bg", typeof(SpriteRenderer));
            bgGo.transform.SetParent(transform, false);
            bgGo.transform.localPosition = Vector3.zero;
            bgGo.transform.localScale = new Vector3(BubbleWidth, BubbleHeight, 1);
            background = bgGo.GetComponent<SpriteRenderer>();
            background.sprite = MakeWhiteSprite();
            background.color = new Color(1f, 1f, 1f, 0.92f);
            background.sortingOrder = 50;

            // Pointy tail triangle below.
            var tailGo = new GameObject("Tail", typeof(MeshFilter), typeof(MeshRenderer));
            tailGo.transform.SetParent(transform, false);
            tailGo.transform.localPosition = new Vector3(0, -BubbleHeight * 0.52f, -0.005f);
            tailGo.transform.localScale = new Vector3(1f, 1f, 1f);
            var tailVerts = new Vector3[]
            {
                new Vector3(-0.18f, 0, 0),
                new Vector3( 0.18f, 0, 0),
                new Vector3( 0,    -0.20f, 0),
            };
            var tailTri = new int[] { 0, 1, 2 };
            var tailMesh = new Mesh { vertices = tailVerts, triangles = tailTri };
            tailMesh.RecalculateNormals();
            tailGo.GetComponent<MeshFilter>().sharedMesh = tailMesh;
            tailGo.GetComponent<MeshRenderer>().sharedMaterial =
                new Material(Shader.Find("Sprites/Default")) { color = new Color(1f, 1f, 1f, 0.92f) };
            tailGo.GetComponent<MeshRenderer>().sortingOrder = 50;

            // Text.
            var txtGo = new GameObject("Text");
            txtGo.transform.SetParent(transform, false);
            txtGo.transform.localPosition = new Vector3(0, 0, 0.02f);
            label = txtGo.AddComponent<TextMesh>();
            label.text = text;
            label.fontSize = 40;
            label.characterSize = 0.03f;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.color = new Color(0.12f, 0.10f, 0.06f);
            txtGo.GetComponent<MeshRenderer>().sortingOrder = 51;
        }

        private IEnumerator Run(float duration)
        {
            // Fade in.
            float elapsed = 0f;
            while (elapsed < FadeInSeconds)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / FadeInSeconds);
                SetAlpha(Mathf.SmoothStep(0, 1, t));
                yield return null;
            }
            SetAlpha(1f);

            // Hold.
            yield return new WaitForSeconds(Mathf.Max(0.05f, duration - FadeInSeconds - FadeOutSeconds));

            // Fade out.
            elapsed = 0f;
            while (elapsed < FadeOutSeconds)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / FadeOutSeconds);
                SetAlpha(1 - Mathf.SmoothStep(0, 1, t));
                yield return null;
            }

            Destroy(gameObject);
        }

        private void SetAlpha(float a)
        {
            if (background != null)
            {
                var c = background.color;
                c.a = a * 0.92f;
                background.color = c;
            }
            if (label != null)
            {
                var c = label.color;
                c.a = a;
                label.color = c;
            }
        }

        private static Sprite _whiteSprite;
        private static Sprite MakeWhiteSprite()
        {
            if (_whiteSprite != null) return _whiteSprite;
            const int size = 8;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "Bubble white";
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) tex.SetPixel(x, y, Color.white);
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f, size);
            return _whiteSprite;
        }
    }
}
