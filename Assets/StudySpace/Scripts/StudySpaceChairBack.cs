using System.Collections.Generic;
using UnityEngine;

namespace StudySpace
{
    // Fixed furniture, independent of the students who sit down or leave.
    public sealed class StudySpaceChairBack : MonoBehaviour
    {
        private static Mesh panelMesh;
        private static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        private Transform seatFrame;
        public string SeatId { get; private set; }
        public Vector3 CushionContact => seatFrame.TransformPoint(new Vector3(0, StudySpaceCharacter.SeatedHipHeight, 0));
        public Vector3 BackCenter => seatFrame.TransformPoint(new Vector3(0, StudySpaceCharacter.SeatedHipHeight + 0.16f, 0.17f));

        public static StudySpaceChairBack Create(SeatLocation seat)
        {
            var root = new GameObject("Chair backrest " + seat.Id);
            root.transform.position = new Vector3(seat.Position.x, seat.Position.y, StudySpaceCharacter.MapDepth);
            root.transform.localRotation = Quaternion.Euler(-StudySpaceCharacter.MapPitch, 0, 0);
            root.transform.localScale = Vector3.one * StudySpaceCharacter.StudentScale;
            var back = root.AddComponent<StudySpaceChairBack>();
            back.SeatId = seat.Id;
            back.seatFrame = new GameObject("Chair orientation").transform;
            back.seatFrame.SetParent(root.transform, false);
            back.seatFrame.localRotation = Quaternion.Euler(0, StudySpaceCharacter.FacingAngle(seat.Facing), 0);
            Vector2 correction = seat.Position - (Vector2)back.CushionContact;
            root.transform.position += new Vector3(correction.x, correction.y, 0);

            Color color = seat.Accessible ? new Color(0.15f, 0.42f, 0.40f) : new Color(0.34f, 0.40f, 0.31f);
            if (!materials.TryGetValue(color, out Material material))
            {
                material = new Material(Shader.Find("StudySpace/Faceted")) { color = color };
                materials[color] = material;
            }
            if (panelMesh == null) panelMesh = CreatePanel();
            var panel = new GameObject("Upholstered chair back", typeof(MeshFilter), typeof(MeshRenderer));
            panel.transform.SetParent(back.seatFrame, false);
            panel.transform.localPosition = new Vector3(0, StudySpaceCharacter.SeatedHipHeight, 0.17f);
            panel.GetComponent<MeshFilter>().sharedMesh = panelMesh;
            panel.GetComponent<MeshRenderer>().sharedMaterial = material;
            return back;
        }

        private static Mesh CreatePanel()
        {
            // A slim bevelled panel follows the drawn chair silhouette.
            var outline = new[]
            {
                new Vector2(-0.18f, 0), new Vector2(0.18f, 0),
                new Vector2(0.235f, 0.04f), new Vector2(0.235f, 0.26f),
                new Vector2(0.18f, 0.32f), new Vector2(-0.18f, 0.32f),
                new Vector2(-0.235f, 0.26f), new Vector2(-0.235f, 0.04f)
            };
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                int start = vertices.Count;
                float z = side == 0 ? -0.035f : 0.035f;
                vertices.Add(new Vector3(0, 0.16f, z));
                foreach (Vector2 point in outline) vertices.Add(new Vector3(point.x, point.y, z));
                for (int index = 0; index < outline.Length; index++)
                {
                    triangles.Add(start);
                    triangles.Add(start + 1 + (side == 0 ? (index + 1) % outline.Length : index));
                    triangles.Add(start + 1 + (side == 0 ? index : (index + 1) % outline.Length));
                }
            }
            for (int index = 0; index < outline.Length; index++)
            {
                Vector2 a = outline[index];
                Vector2 b = outline[(index + 1) % outline.Length];
                int start = vertices.Count;
                vertices.Add(new Vector3(a.x, a.y, -0.035f));
                vertices.Add(new Vector3(b.x, b.y, -0.035f));
                vertices.Add(new Vector3(b.x, b.y, 0.035f));
                vertices.Add(new Vector3(a.x, a.y, 0.035f));
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            var mesh = new Mesh { name = "Bevelled illustrated chair back" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
