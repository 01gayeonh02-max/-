using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlurryMemory
{
    /// <summary>
    /// 잔디와 들꽃. 맨흙뿐이던 골목과 마을에 풀을 심는다. 한 포기씩 고르게 흩뿌리면 흙에 가시가 꽂힌 것처럼 보여서,
    /// "풀밭 무더기"로 심는다: 담 밑·집 둘레·나무 밑과 마을 빈터 곳곳에 무더기를 놓고, 그 안은 촘촘하게(가운데가 길고 가장자리는 짧게),
    /// 무더기 사이는 맨흙 그대로 둔다. 바닥에는 납작한 잎을 깔아 흙이 덜 비치고, 잎은 밑동이 어둡고 끝이 밝다.
    /// 사람이 모이는 멍석 둘레와 전차 선로, 개울 위에는 심지 않는다. 충돌체가 없어 걷는 데에는 아무 영향이 없다.
    /// 화면마다 같은 씨앗으로 같은 자리에 난다. 씬에는 아무것도 저장하지 않는다.
    /// </summary>
    public sealed class DuskGreenery : MonoBehaviour
    {
        [Tooltip("풀밭 무더기를 놓아 볼 자리 수. 실제로 나는 것은 이 가운데 일부다.")]
        public int patches = 1500;
        [Tooltip("무더기 안 1㎡에 심는 풀포기 수.")]
        public float density = 13f;
        public int seed = 1221;

        /// <summary>심긴 무더기·풀포기·꽃송이·세모 수(검수용).</summary>
        public int Patches { get; private set; }
        public int Tufts { get; private set; }
        public int Flowers { get; private set; }
        public int Triangles { get; private set; }

        // 해 질 녘 흙빛에 묻히는 색: 밑동은 어둡게, 끝은 조금 밝게
        static readonly Color[] BaseColours = { new(0.12f, 0.19f, 0.08f), new(0.15f, 0.21f, 0.085f), new(0.20f, 0.22f, 0.10f) };
        static readonly Color[] TipColours = { new(0.23f, 0.34f, 0.14f), new(0.30f, 0.37f, 0.16f), new(0.38f, 0.38f, 0.19f) };
        static readonly Color[] PetalColours = { new(0.86f, 0.84f, 0.76f), new(0.86f, 0.68f, 0.2f), new(0.74f, 0.42f, 0.55f) };

        sealed class Sheet
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<int> t = new List<int>();
            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
                t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
        }

        IEnumerator Start()
        {
            // 놀잇감과 마을 꾸밈(돌담·나무)이 선 뒤에 심는다
            yield return null;
            yield return null;
            yield return null;
            if (!Application.isBatchMode) Build();
        }

        Vector3 yard;
        float streamZ;
        readonly List<Vector3> rail = new List<Vector3>();
        readonly List<Bounds> laid = new List<Bounds>();      // 바닥에 깔린 것(멍석·놀이판 …): 충돌체가 없어도 그 위에는 안 심는다

        // 맨땅이고 비워 둘 곳이 아니면 그 자리(땅 위 점)를 돌려준다
        bool Soil(Vector3 at, out Vector3 ground)
        {
            ground = at;
            if (!Physics.Raycast(at + Vector3.up * 8f, Vector3.down, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!hit.collider.name.StartsWith("Ground") || hit.point.y > 0.3f || hit.normal.y < 0.9f) return false;      // 지붕·마루·돌 위가 아니다
            ground = hit.point;
            Vector2 flat = new Vector2(ground.x - yard.x, ground.z - yard.z);
            if (flat.magnitude < 6.4f) return false;                                              // 멍석 둘레
            if (Mathf.Abs(ground.z - streamZ) < 1.5f && ground.x > yard.x - 5f) return false;     // 개울
            if (NearRail(ground, 1.7f)) return false;
            if (Physics.CheckSphere(ground + Vector3.up * 0.45f, 0.14f, ~0, QueryTriggerInteraction.Ignore)) return false;      // 무언가의 속
            for (int i = 0; i < laid.Count; i++)
            {
                var b = laid[i];
                if (ground.x > b.min.x && ground.x < b.max.x && ground.z > b.min.z && ground.z < b.max.z) return false;
            }
            return true;
        }

        void Build()
        {
            var game = GetComponent<DuskLiarGame>();
            var stage = GetComponent<DuskLiarStage>();
            if (game == null) return;
            game.EnsureLayout();
            yard = game.YardCenter;
            streamZ = yard.z + 37f;
            var tram = FindFirstObjectByType<DuskRailTram>();
            if (tram != null)
                foreach (var p in tram.points) rail.Add(tram.transform.parent != null ? tram.transform.parent.TransformPoint(p) : p);

            foreach (var drawn in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var b = drawn.bounds;
                if (drawn.name.StartsWith("Ground") || b.min.y > 0.3f || b.max.y > 0.6f || b.size.x > 6f || b.size.z > 6f) continue;
                if (b.size.x * b.size.z < 0.15f) continue;
                b.Expand(0.24f);
                laid.Add(b);
            }
            int kinds = BaseColours.Length;
            var low = new Sheet[kinds];
            var high = new Sheet[kinds];
            var moss = new Sheet[kinds];      // 풀 밑에 깔리는 이끼빛 바닥(흙빛을 섞어 스티커처럼 뜨지 않게)
            for (int i = 0; i < kinds; i++) moss[i] = new Sheet();
            var petals = new Sheet[PetalColours.Length];
            for (int i = 0; i < kinds; i++) { low[i] = new Sheet(); high[i] = new Sheet(); }
            for (int i = 0; i < petals.Length; i++) petals[i] = new Sheet();
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            for (int k = 0; k < patches; k++)
            {
                var centre = new Vector3(R(-22f, 52f), 0f, R(-42f, 30f));
                float keep = R(0f, 1f), radius01 = R(0f, 1f);
                int tone = rng.Next(kinds), bloom = rng.Next(4) == 0 ? rng.Next(petals.Length) : -1;
                if (!Soil(centre, out centre)) continue;
                bool edge = Physics.CheckSphere(centre + Vector3.up * 0.6f, 1.0f, ~0, QueryTriggerInteraction.Ignore);      // 담·집·나무 곁
                bool village = centre.x > yard.x && centre.z > yard.z + 17f;
                if (keep > (edge ? 0.95f : village ? 0.5f : 0.12f)) continue;
                float radius = edge ? Mathf.Lerp(0.7f, 1.4f, radius01) : Mathf.Lerp(1.0f, 2.6f, radius01 * radius01);
                int count = Mathf.RoundToInt(density * Mathf.PI * radius * radius * 0.6f);
                Patches++;

                for (int n = 0; n < count; n++)
                {
                    // 가운데로 몰리게: 반지름을 고르게 뽑으면 넓이로는 가운데가 촘촘하다
                    float d = R(0f, 1f), a = R(0f, Mathf.PI * 2f);
                    d *= 1f + 0.25f * Mathf.Sin(a * 3f + radius * 7f);      // 동그라미가 아니라 울퉁불퉁하게
                    if (!Soil(centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (d * radius), out var p)) continue;
                    int c = rng.Next(5) == 0 ? rng.Next(kinds) : tone;
                    float tall = Mathf.Lerp(0.17f, 0.05f, Mathf.Clamp01(d)) * R(0.75f, 1.25f) * (edge ? 1.3f : 1f);

                    // 바닥에 깔린 풀: 울퉁불퉁한 여섯 모 한 장. 촘촘한 데서는 서로 겹쳐 흙을 덮는다
                    if (d < 0.62f)      // 촘촘한 속에만 깐다(가장자리 포기 밑에 깔면 딱지처럼 보인다)
                    {
                        float reach = R(0.13f, 0.22f), spin = R(0f, 1f);
                        Vector3 root = p + Vector3.up * R(0.008f, 0.02f), first = root, last = root;
                        for (int s = 0; s <= 6; s++)
                        {
                            float fa = (s % 6 + spin) * Mathf.PI / 3f;
                            Vector3 rim = s == 6 ? first : root + new Vector3(Mathf.Cos(fa), 0f, Mathf.Sin(fa)) * (reach * R(0.6f, 1.1f));
                            if (s == 0) first = rim; else moss[c].Tri(root, last, rim);
                            last = rim;
                        }
                    }
                    // 선 잎 3~5장: 밑동(어두운 색)과 끝(밝은 색) 두 마디로 휜다
                    int blades = rng.Next(3, 6);
                    for (int b = 0; b < blades; b++)
                    {
                        float ba = R(0f, Mathf.PI * 2f), lean = R(0.15f, 0.7f), h = tall * R(0.6f, 1.2f), half = R(0.012f, 0.022f);
                        var dir = new Vector3(Mathf.Cos(ba), 0f, Mathf.Sin(ba));
                        var side = new Vector3(-dir.z, 0f, dir.x) * half;
                        Vector3 root = p + dir * R(0f, 0.07f);
                        Vector3 mid = root + dir * (h * lean * 0.3f) + Vector3.up * (h * 0.55f);
                        Vector3 tip = root + dir * (h * lean) + Vector3.up * h;
                        low[c].Quad(root - side, root + side, mid + side * 0.7f, mid - side * 0.7f);
                        high[c].Tri(mid - side * 0.7f, mid + side * 0.7f, tip);
                    }
                    Tufts++;

                    // 들꽃은 꽃이 피는 무더기에만, 한 가지 색으로 작게
                    if (bloom < 0 || rng.Next(7) != 0) continue;
                    float fh = tall + R(0.04f, 0.1f), r = R(0.016f, 0.026f);
                    Vector3 top = p + new Vector3(R(-0.03f, 0.03f), fh, R(-0.03f, 0.03f));
                    low[c].Tri(p + new Vector3(0.004f, 0f, 0f), p - new Vector3(0.004f, 0f, 0f), top);
                    low[c].Tri(p + new Vector3(0f, 0f, 0.004f), p - new Vector3(0f, 0f, 0.004f), top);
                    Vector3 face = (Vector3.up + new Vector3(R(-0.4f, 0.4f), 0f, R(-0.4f, 0.4f))).normalized;
                    Vector3 u = Vector3.Cross(face, Vector3.right).normalized, w = Vector3.Cross(face, u);
                    float turn = R(0f, 1f);
                    for (int s = 0; s < 5; s++)      // 꽃잎 다섯 장
                    {
                        float a0 = (s + turn - 0.36f) * Mathf.PI * 0.4f, a1 = (s + turn + 0.36f) * Mathf.PI * 0.4f;
                        petals[bloom].Tri(top, top + (u * Mathf.Cos(a0) + w * Mathf.Sin(a0)) * r + face * 0.005f, top + (u * Mathf.Cos(a1) + w * Mathf.Sin(a1)) * r + face * 0.005f);
                    }
                    Flowers++;
                }
            }

            var template = stage != null ? stage.litTemplate : null;
            for (int i = 0; i < kinds; i++)
            {
                Grow("Grass Low " + i, low[i], template, BaseColours[i]);
                Grow("Grass Moss " + i, moss[i], template, Color.Lerp(BaseColours[i], new Color(0.19f, 0.145f, 0.10f), 0.5f));
                Grow("Grass High " + i, high[i], template, TipColours[i]);
            }
            for (int i = 0; i < petals.Length; i++) Grow("Flowers " + i, petals[i], template, PetalColours[i]);
        }

        bool NearRail(Vector3 p, float within)
        {
            for (int i = 0; i + 1 < rail.Count; i++)
            {
                Vector3 a = rail[i], b = rail[i + 1], ab = b - a;
                ab.y = 0;
                Vector3 ap = p - a;
                ap.y = 0;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
                if ((ap - ab * t).sqrMagnitude < within * within) return true;
            }
            return false;
        }

        void Grow(string name, Sheet sheet, Material template, Color colour)
        {
            if (sheet.t.Count == 0) return;
            Triangles += sheet.t.Count / 3;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(sheet.v);
            var up = new Vector3[sheet.v.Count];      // 빛은 땅처럼 받는다(잎마다 번들거리지 않게)
            for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;
            mesh.SetNormals(up);
            mesh.SetTriangles(sheet.t, 0);
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var drawn = go.AddComponent<MeshRenderer>();
            var shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Lit");
            var m = template != null ? new Material(template) : new Material(shader);
            m.name = name;
            foreach (var map in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
                if (m.HasProperty(map)) m.SetTexture(map, null);
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.DisableKeyword("_EMISSION");
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);      // 잎은 양면
            m.doubleSidedGI = true;
            drawn.sharedMaterial = m;
            drawn.shadowCastingMode = ShadowCastingMode.Off;
            drawn.receiveShadows = true;
        }
    }
}
