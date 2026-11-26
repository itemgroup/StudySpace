using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StudySpace
{
    public sealed class StudySpaceCharacter : MonoBehaviour
    {
        private static Mesh roundMesh;
        private static Mesh bodyMesh;
        private static readonly Dictionary<Color, Material> Materials = new Dictionary<Color, Material>();
        private Transform heading;
        private Transform torso;
        private Transform leftArm;
        private Transform rightArm;
        private Transform leftLeg;
        private Transform rightLeg;
        private Transform leftKnee;
        private Transform rightKnee;
        private Transform leftElbow;
        private Transform rightElbow;
        private Transform head;
        private Transform turningPage;
        private Transform seatedProps;
        private MeshRenderer[] lowerBody;
        private MaterialPropertyBlock depthProperties;
        private bool renderedSeated;
        internal const float MapPitch = 45f;
        internal const float StudentScale = 0.76f;
        internal const float SeatedHipHeight = 0.30f;
        internal const float MapDepth = -0.85f;
        private bool seated;
        private bool walking;
        private bool pointing;
        private bool inSeatTransition;
        private float seatBlend;
        private float facing;
        private float phase;
        private float activitySpeed;
        private float walkBlend;
        private string activity;

        public string AnimationState => inSeatTransition ? "Taking or leaving seat" :
            walking ? "Walking" : pointing ? "Pointing" : seated ? activity : "Idle";

        public string SeatedSeatId { get; private set; }
        public SeatLocation LocalChair { get; private set; }
        public Vector2 PelvisPosition => torso.position;
        public Vector2 MapForward => ((Vector2)heading.TransformDirection(Vector3.back)).normalized;

        public static StudySpaceCharacter Create(string name, Vector3 position, Color outfit,
            bool isLibrarian, string activity = null)
        {
            var root = new GameObject(name);
            root.transform.position = new Vector3(position.x, position.y, MapDepth);
            var character = root.AddComponent<StudySpaceCharacter>();
            character.Build(outfit, isLibrarian, activity);
            SpriteRenderer shadow = StudySpaceSprites.Disc("Contact shadow", position + new Vector3(0, -0.025f, -0.3f),
                new Vector2(0.40f, 0.15f), new Color(0.08f, 0.15f, 0.12f, 0.20f), 1);
            shadow.transform.SetParent(root.transform, true);
            return character;
        }

        public void SetSeatedFacing(Vector2 direction)
        {
            facing = FacingAngle(direction);
            heading.localRotation = Quaternion.Euler(0, facing, 0);
        }

        public void SeatAt(SeatLocation seat)
        {
            inSeatTransition = false;
            SetPosture(true);
            walking = pointing = false;
            walkBlend = 0;
            SetSeatedFacing(seat.Facing);
            // Align the pelvis to the illustrated cushion, accounting for the model projection.
            Vector2 correction = seat.Position - PelvisPosition;
            transform.position += new Vector3(correction.x, correction.y, 0);
            SeatedSeatId = seat.Id;
            LocalChair = seat;
            ApplyPose(phase, 0);
        }

        /// <summary>Sit down at the current world position, facing the given direction.
        /// Used for the librarian sitting behind the reception counter.</summary>
        public void SitHere(Vector2 lookAt)
        {
            inSeatTransition = false;
            SetPosture(true);
            walking = pointing = false;
            walkBlend = 0;
            SetSeatedFacing(lookAt);
            SeatedSeatId = null;
            LocalChair = null;
            ApplyPose(phase, 0);
        }

        internal static float FacingAngle(Vector2 direction) =>
            Mathf.Atan2(-direction.x, -direction.y / Mathf.Sin(MapPitch * Mathf.Deg2Rad)) * Mathf.Rad2Deg;

        private void SetPosture(bool sit)
        {
            seated = sit;
            if (!sit) SeatedSeatId = null;
            if (seatedProps != null && seatedProps.gameObject.activeSelf != sit)
                seatedProps.gameObject.SetActive(sit);
            SetSeatBlend(sit ? 1 : 0);
        }

        private void SetSeatBlend(float amount)
        {
            if (amount == seatBlend) return;
            seatBlend = amount;
            float hips = Mathf.Lerp(0.48f, SeatedHipHeight, amount);
            torso.localPosition = new Vector3(0, hips, 0);
            leftLeg.localPosition = new Vector3(-0.10f, hips, 0);
            rightLeg.localPosition = new Vector3(0.10f, hips, 0);
            bool underFurniture = amount > 0.08f;
            if (renderedSeated != underFurniture)
            {
                if (depthProperties == null) depthProperties = new MaterialPropertyBlock();
                depthProperties.SetFloat("_DepthOffset", underFurniture ? 0.45f : 0);
                foreach (MeshRenderer renderer in lowerBody) renderer.SetPropertyBlock(depthProperties);
                renderedSeated = underFurniture;
            }
        }

        public void Pause()
        {
            walking = pointing = inSeatTransition = false;
            walkBlend = 0;
        }

        public IEnumerator WalkAlong(IReadOnlyList<Vector2> path, float speed, Func<Vector2, bool> canStep = null)
        {
            foreach (Vector2 target in path)
            {
                while (((Vector2)transform.position - target).sqrMagnitude > 0.000025f)
                {
                    Vector2 current = transform.position;
                    Vector2 next = Vector2.MoveTowards(current, target, speed * Time.deltaTime);
                    if (canStep == null || canStep(next))
                    {
                        Walk(target - current);
                        SetMapPosition(next);
                    }
                    else Pause();
                    yield return null;
                }
                SetMapPosition(target);
            }
            Pause();
        }

        public IEnumerator TakeSeat(SeatLocation seat, AisleNavigation navigation)
        {
            LocalChair = seat;
            yield return WalkAlong(new[] { navigation.ChairTurn(seat) }, 1.1f);
            yield return WalkAlong(new[] { seat.ChairEntry }, 1.0f);
            Stand(seat.Facing);
            Vector2 cushionRoot = seat.Position - (Vector2)heading.TransformVector(Vector3.up * SeatedHipHeight);
            yield return BlendSeat(seat, cushionRoot, 1);
            SeatAt(seat);
        }

        public IEnumerator LeaveChair(AisleNavigation navigation)
        {
            SeatLocation seat = LocalChair;
            if (seat == null) yield break;
            if (seatBlend > 0)
            {
                seated = false;
                SeatedSeatId = null;
                if (seatedProps != null) seatedProps.gameObject.SetActive(false);
                yield return BlendSeat(seat, seat.ChairEntry, 0);
            }
            yield return WalkAlong(new[] { navigation.ChairTurn(seat), seat.Approach }, 1.1f);
            LocalChair = null;
            Stand(-seat.Facing);
        }

        private IEnumerator BlendSeat(SeatLocation seat, Vector2 destination, float targetBlend)
        {
            Pause();
            inSeatTransition = true;
            Vector2 origin = transform.position;
            float startBlend = seatBlend;
            Quaternion startAngle = heading.localRotation;
            facing = FacingAngle(seat.Facing);
            Quaternion endAngle = Quaternion.Euler(0, facing, 0);
            const float duration = 0.46f;
            for (float time = 0; time < duration; time += Time.deltaTime)
            {
                float turn = Mathf.SmoothStep(0, 1, time / 0.19f);
                float blend = Mathf.SmoothStep(0, 1, time / duration);
                heading.localRotation = Quaternion.Slerp(startAngle, endAngle, turn);
                SetMapPosition(Vector2.Lerp(origin, destination, blend));
                SetSeatBlend(Mathf.Lerp(startBlend, targetBlend, blend));
                yield return null;
            }
            SetMapPosition(destination);
            SetSeatBlend(targetBlend);
            inSeatTransition = false;
        }

        private void SetMapPosition(Vector2 position) =>
            transform.position = new Vector3(position.x, position.y, transform.position.z);

        public void Walk(Vector2 direction)
        {
            SetPosture(false);
            walking = true;
            pointing = false;
            if (direction.sqrMagnitude > 0.001f)
                facing = FacingAngle(direction);
        }

        public void Stand(Vector2 lookAt, bool indicateSeat = false)
        {
            SetPosture(false);
            walking = false;
            pointing = indicateSeat;
            if (lookAt.sqrMagnitude > 0.001f)
                facing = FacingAngle(lookAt);
        }

        private void Build(Color outfit, bool librarian, string activity)
        {
            this.activity = activity ?? "Idle";
            activitySpeed = activity == "typing" ? 5f : 1.8f;
            phase = UnityEngine.Random.Range(0, Mathf.PI * 2);
            var tilt = new GameObject("Map perspective").transform;
            tilt.SetParent(transform, false);
            tilt.localRotation = Quaternion.Euler(-MapPitch, 0, 0);
            tilt.localScale = Vector3.one * (librarian ? 0.86f : StudentScale);
            heading = new GameObject("Facing").transform;
            heading.SetParent(tilt, false);
            int variant = (name.Length + Mathf.RoundToInt(outfit.r * 20)) % 4;
            Color skin = Color.Lerp(new Color(0.93f, 0.73f, 0.53f), new Color(0.51f, 0.31f, 0.20f), variant * 0.22f);
            Color hair = Color.Lerp(new Color(0.12f, 0.10f, 0.09f), new Color(0.42f, 0.27f, 0.13f), variant * 0.22f);
            Color trousers = new Color(0.15f, 0.22f, 0.26f);
            Color shoe = new Color(0.10f, 0.13f, 0.14f);
            float hips = seated ? SeatedHipHeight : 0.48f;
            torso = Joint("Body", heading, new Vector3(0, hips, 0));
            Part("Tailored shirt", torso, new Vector3(0, 0.22f, 0), new Vector3(0.38f, 0.40f, 0.25f), outfit, false);
            Part("Collar", torso, new Vector3(0, 0.42f, -0.04f), new Vector3(0.19f, 0.06f, 0.18f), new Color(0.95f, 0.92f, 0.81f), false);
            Part("Neck", torso, new Vector3(0, 0.46f, 0), new Vector3(0.12f, 0.15f, 0.13f), skin);
            head = Joint("Head and expression", torso, new Vector3(0, 0.63f, -0.01f));
            Part("Head", head, Vector3.zero, new Vector3(0.30f, 0.34f, 0.29f), skin);
            Part("Hair", head, new Vector3(0, 0.12f, 0.025f), new Vector3(0.33f, 0.18f, 0.30f), hair);
            if (variant == 1 || variant == 3)
                Part("Hair bun", head, new Vector3(0, 0.10f, 0.15f), new Vector3(0.20f, 0.20f, 0.19f), hair);
            Part("Nose", head, new Vector3(0, -0.01f, -0.16f), new Vector3(0.05f, 0.06f, 0.07f), skin);
            Part("Left eye", head, new Vector3(-0.061f, 0.03f, -0.143f), new Vector3(0.023f, 0.026f, 0.023f), shoe);
            Part("Right eye", head, new Vector3(0.061f, 0.03f, -0.143f), new Vector3(0.023f, 0.026f, 0.023f), shoe);
            if (variant == 0)
                Part("Glasses bridge", head, new Vector3(0, 0.03f, -0.16f), new Vector3(0.18f, 0.013f, 0.015f), shoe, false);
            leftArm = Arm("Left", torso, -1, outfit, skin);
            rightArm = Arm("Right", torso, 1, outfit, skin);
            leftElbow = leftArm.Find("Elbow");
            rightElbow = rightArm.Find("Elbow");
            leftLeg = Leg("Left", heading, -1, hips, trousers, shoe);
            rightLeg = Leg("Right", heading, 1, hips, trousers, shoe);
            var legRenderers = new List<MeshRenderer>(leftLeg.GetComponentsInChildren<MeshRenderer>());
            legRenderers.AddRange(rightLeg.GetComponentsInChildren<MeshRenderer>());
            lowerBody = legRenderers.ToArray();
            leftKnee = leftLeg.Find("Knee");
            rightKnee = rightLeg.Find("Knee");
            if (librarian)
            {
                Part("Gold name badge", torso, new Vector3(0.10f, 0.30f, -0.14f), new Vector3(0.095f, 0.055f, 0.025f), new Color(1f, 0.76f, 0.30f), false);
                Part("Tie", torso, new Vector3(0, 0.30f, -0.15f), new Vector3(0.055f, 0.20f, 0.03f), new Color(0.85f, 0.62f, 0.26f), false);
            }
            else
            {
                seatedProps = Joint("Seated activity props", heading, Vector3.zero);
                if (activity == "typing")
                {
                    Part("Laptop keyboard", seatedProps, new Vector3(0, 0.49f, -0.36f), new Vector3(0.45f, 0.025f, 0.30f), new Color(0.50f, 0.57f, 0.56f), false);
                    Part("Laptop screen", seatedProps, new Vector3(0, 0.63f, -0.49f), new Vector3(0.45f, 0.28f, 0.025f), new Color(0.13f, 0.27f, 0.29f), false);
                    Part("Screen glow", seatedProps, new Vector3(0, 0.64f, -0.47f), new Vector3(0.37f, 0.19f, 0.018f), new Color(0.48f, 0.73f, 0.72f), false);
                }
                else if (activity != "whispering" && activity != "group discussion")
                {
                    Part("Open book", seatedProps, new Vector3(0, 0.49f, -0.35f), new Vector3(0.42f, 0.035f, 0.28f), new Color(0.96f, 0.89f, 0.71f), false);
                    turningPage = Joint("Turning page", seatedProps, new Vector3(0, 0.515f, -0.35f));
                    Part("Page", turningPage, new Vector3(0.10f, 0, 0), new Vector3(0.20f, 0.008f, 0.26f), new Color(1f, 0.96f, 0.83f), false);
                    Part("Book spine", seatedProps, new Vector3(0, 0.515f, -0.35f), new Vector3(0.018f, 0.018f, 0.28f), outfit, false);
                }
                seatedProps.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            ApplyPose(Time.time * (walking ? 9f : activitySpeed) + phase, Time.deltaTime);
        }

        private void ApplyPose(float time, float delta)
        {
            walkBlend = Mathf.MoveTowards(walkBlend, walking ? 1 : 0, delta * 6);
            float swing = Mathf.Sin(time) * 25f * walkBlend;
            if (!inSeatTransition)
                heading.localRotation = Quaternion.Slerp(heading.localRotation, Quaternion.Euler(0, facing, 0), delta * 12f);
            torso.localRotation = Quaternion.Euler((-8f + Mathf.Sin(time) * 2f) * seatBlend, 0, walking ? Mathf.Sin(time) * 2f : 0);
            leftLeg.localRotation = Quaternion.Euler(Mathf.Lerp(swing, 85f, seatBlend), 0, 0);
            rightLeg.localRotation = Quaternion.Euler(Mathf.Lerp(-swing, 85f, seatBlend), 0, 0);
            leftKnee.localRotation = rightKnee.localRotation = Quaternion.Euler(-85f * seatBlend, 0, 0);
            bool talking = activity == "whispering" || activity == "group discussion";
            float hands = activity == "typing" ? Mathf.Sin(time * 2) * 5 : Mathf.Sin(time) * 2;
            float seatedRightArm = talking ? 30 + Mathf.Max(0, Mathf.Sin(time)) * 35 : 35 - hands;
            leftArm.localRotation = Quaternion.Euler(Mathf.Lerp(-swing, 35 + hands, seatBlend), 0, 5);
            rightArm.localRotation = Quaternion.Euler(Mathf.Lerp(pointing ? 70 : swing, seatedRightArm, seatBlend), 0, talking ? -20 : -5);
            leftElbow.localRotation = Quaternion.Euler(Mathf.Lerp(12, 50, seatBlend), 0, 0);
            rightElbow.localRotation = Quaternion.Euler(Mathf.Lerp(pointing ? 20 : 12, 50, seatBlend), 0, 0);
            head.localRotation = Quaternion.Euler(talking ? 0 : -6 * seatBlend, talking ? Mathf.Sin(time * 0.5f) * 12 * seatBlend : 0, Mathf.Sin(time * 0.4f) * 1.5f);
            if (turningPage != null)
                turningPage.localRotation = Quaternion.Euler(0, 0, Mathf.Pow(Mathf.Max(0, Mathf.Sin(time * 0.3f)), 12) * 130);
        }

        private static Transform Arm(string side, Transform parent, int sign, Color outfit, Color skin)
        {
            Transform joint = Joint(side + " shoulder", parent, new Vector3(sign * 0.22f, 0.37f, 0));
            Part(side + " sleeve", joint, new Vector3(0, -0.105f, 0), new Vector3(0.14f, 0.24f, 0.16f), outfit);
            Transform elbow = Joint("Elbow", joint, new Vector3(0, -0.20f, 0));
            Part(side + " forearm", elbow, new Vector3(0, -0.07f, 0), new Vector3(0.11f, 0.16f, 0.12f), skin);
            Part(side + " hand", elbow, new Vector3(0, -0.17f, 0), new Vector3(0.11f, 0.11f, 0.10f), skin);
            return joint;
        }

        private static Transform Leg(string side, Transform parent, int sign, float hips, Color trousers, Color shoe)
        {
            Transform joint = Joint(side + " hip", parent, new Vector3(sign * 0.10f, hips, 0));
            Part(side + " thigh", joint, new Vector3(0, -0.11f, 0), new Vector3(0.15f, 0.22f, 0.17f), trousers, false);
            Transform knee = Joint("Knee", joint, new Vector3(0, -0.22f, 0));
            Part(side + " shin", knee, new Vector3(0, -0.10f, 0), new Vector3(0.14f, 0.20f, 0.16f), trousers, false);
            Part(side + " shoe", knee, new Vector3(0, -0.21f, -0.055f), new Vector3(0.16f, 0.11f, 0.25f), shoe, false);
            return joint;
        }

        private static Transform Joint(string name, Transform parent, Vector3 position)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = position;
            return joint;
        }

        private static void Part(string name, Transform parent, Vector3 position, Vector3 size, Color color, bool rounded = true)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            if (roundMesh == null) roundMesh = CreateMesh(true);
            if (bodyMesh == null) bodyMesh = CreateMesh(false);
            part.GetComponent<MeshFilter>().sharedMesh = rounded ? roundMesh : bodyMesh;
            if (!Materials.TryGetValue(color, out Material material))
            {
                material = new Material(Shader.Find("StudySpace/Faceted")) { color = color };
                Materials[color] = material;
            }
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Mesh CreateMesh(bool rounded)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            const int sides = 8;
            int bands = rounded ? 5 : 1;
            for (int band = 0; band < bands; band++)
            {
                for (int side = 0; side < sides; side++)
                {
                    float lower = (float)band / bands;
                    float upper = (float)(band + 1) / bands;
                    float a = side * Mathf.PI * 2 / sides;
                    float b = (side + 1) * Mathf.PI * 2 / sides;
                    int offset = vertices.Count;
                    vertices.Add(Surface(lower, a, rounded));
                    vertices.Add(Surface(upper, a, rounded));
                    vertices.Add(Surface(upper, b, rounded));
                    vertices.Add(Surface(lower, b, rounded));
                    triangles.AddRange(new[] { offset, offset + 1, offset + 2, offset, offset + 2, offset + 3 });
                    if (!rounded)
                    {
                        int cap = vertices.Count;
                        vertices.Add(new Vector3(0, -0.5f, 0));
                        vertices.Add(Surface(0, a, false));
                        vertices.Add(Surface(0, b, false));
                        vertices.Add(new Vector3(0, 0.5f, 0));
                        vertices.Add(Surface(1, b, false));
                        vertices.Add(Surface(1, a, false));
                        triangles.AddRange(new[] { cap, cap + 1, cap + 2, cap + 3, cap + 4, cap + 5 });
                    }
                }
            }
            var mesh = new Mesh { name = rounded ? "Faceted character ellipsoid" : "Eight sided tailored body" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 Surface(float height, float angle, bool rounded)
        {
            float radius = rounded ? Mathf.Sin(height * Mathf.PI) * 0.5f : Mathf.Lerp(0.43f, 0.5f, height);
            float y = rounded ? -Mathf.Cos(height * Mathf.PI) * 0.5f : height - 0.5f;
            return new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
        }
    }
}
