using UnityEngine;

namespace StudySpace
{
    /// <summary>
    /// Procedurally built reception desk that sits mid-way up the entrance
    /// aisle. Consists of a long wooden top with a darker back panel, plus a
    /// small rectangular computer monitor perched in the middle.
    /// </summary>
    public sealed class ReceptionDesk : MonoBehaviour
    {
        public static ReceptionDesk Create()
        {
            var root = new GameObject("Reception Desk");
            root.transform.position = new Vector3(
                LibraryLayout.ReceptionDeskPos.x,
                LibraryLayout.ReceptionDeskPos.y,
                StudySpaceCharacter.MapDepth - 0.05f); // just in front of the seated librarian so the counter reads as foreground
            root.transform.localRotation = Quaternion.Euler(-StudySpaceCharacter.MapPitch, 0, 0);
            var desk = root.AddComponent<ReceptionDesk>();
            desk.Build();
            return desk;
        }

        private void Build()
        {
            var woodMat   = new Material(Shader.Find("StudySpace/Faceted"))
                { color = new Color(0.45f, 0.32f, 0.18f) };
            var darkMat   = new Material(Shader.Find("StudySpace/Faceted"))
                { color = new Color(0.28f, 0.18f, 0.10f) };
            var screenMat = new Material(Shader.Find("StudySpace/Faceted"))
                { color = new Color(0.12f, 0.16f, 0.22f) };
            var bezelMat  = new Material(Shader.Find("StudySpace/Faceted"))
                { color = new Color(0.18f, 0.15f, 0.12f) };

            Vector2 size = LibraryLayout.ReceptionDeskSize; // 1.60 x 0.35

            // --- Desk top: a thin slab standing vertically in the illustrated view
            CreatePanel("Desk top",
                new Vector3(0, 0.175f, 0), // half-height offset so bottom sits at -0.35
                new Vector3(size.x, size.y, 0.12f), woodMat);

            // --- Back panel: taller slightly behind the top, facing the librarian
            CreatePanel("Back panel",
                new Vector3(0, 0.38f, 0.05f),
                new Vector3(size.x, 0.45f, 0.06f), darkMat);

            // --- Front trim strip (visible from the visitor side)
            CreatePanel("Front trim",
                new Vector3(0, 0.04f, -0.05f),
                new Vector3(size.x - 0.10f, 0.06f, 0.03f), darkMat);

            // --- Computer monitor in the middle of the desk
            CreatePanel("Monitor stand",
                new Vector3(0, 0.22f, 0.06f),
                new Vector3(0.12f, 0.05f, 0.04f), bezelMat);
            CreatePanel("Monitor screen",
                new Vector3(0, 0.34f, 0.09f),
                new Vector3(0.32f, 0.22f, 0.02f), bezelMat);
            CreatePanel("Monitor glass",
                new Vector3(0, 0.34f, 0.105f),
                new Vector3(0.28f, 0.18f, 0.005f), screenMat);

            // --- Small desk lamp on the right
            CreatePanel("Lamp base",
                new Vector3(0.55f, 0.19f, 0),
                new Vector3(0.08f, 0.04f, 0.04f), bezelMat);
            CreatePanel("Lamp arm",
                new Vector3(0.55f, 0.30f, 0),
                new Vector3(0.02f, 0.18f, 0.02f), bezelMat);
            CreatePanel("Lamp shade",
                new Vector3(0.55f, 0.40f, -0.02f),
                new Vector3(0.12f, 0.08f, 0.08f),
                new Material(Shader.Find("StudySpace/Faceted"))
                    { color = new Color(0.98f, 0.90f, 0.55f) });
        }

        private void CreatePanel(string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}
