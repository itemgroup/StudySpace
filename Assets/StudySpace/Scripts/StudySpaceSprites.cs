using UnityEngine;

namespace StudySpace
{
    public static class StudySpaceSprites
    {
        private static Sprite disc;

        public static SpriteRenderer Disc(string name, Vector3 position, Vector2 size, Color color, int order)
        {
            if (disc == null)
            {
                const int resolution = 64;
                var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
                texture.name = "Soft circular marker";
                texture.filterMode = FilterMode.Bilinear;
                for (int y = 0; y < resolution; y++)
                    for (int x = 0; x < resolution; x++)
                    {
                        float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * resolution * 0.5f);
                        texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(resolution * 0.5f - distance)));
                    }
                texture.Apply();
                disc = Sprite.Create(texture, new Rect(0, 0, resolution, resolution), Vector2.one * 0.5f, resolution);
            }
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.position = position;
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            var renderer = go.GetComponent<SpriteRenderer>();
            renderer.sprite = disc;
            renderer.color = color;
            renderer.sortingOrder = order;
            return renderer;
        }
    }
}
