using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlurryMemory.EditorTools
{
    /// <summary>
    /// The three reconstructed shop pieces (press, sewing machine, bread basket) come out of the reconstruction in the
    /// frame of the photograph they were made from: turned about the vertical and tipped, so on a level table only one
    /// corner touched and the rest hung in the air. Nothing about their shape is changed here. On import the mesh is
    /// only turned into its own frame: the direction most of its flat faces agree on becomes up, its sides are squared
    /// to the axes, and its pivot goes to the middle of its foot. The FBX files and the Blender sources stay as they are.
    /// </summary>
    public sealed class DuskPropLevelImport : AssetPostprocessor
    {
        static readonly HashSet<string> Names = new() { "BukchonPress", "BukchonSewingMachine", "BukchonBakeryCase" };
        static readonly HashSet<string> Standing = new() { "BukchonPrintStock", "BukchonTailorStock", "BukchonBakeryStock" };
        const float Cone = 0.9781f;         // cos 12 degrees: a face counts for a direction within this

        public override uint GetVersion() => 8;

        void OnPostprocessModel(GameObject root)
        {
            string name = Path.GetFileNameWithoutExtension(assetPath);
            bool level = Names.Contains(name), stand = Standing.Contains(name);
            if (!level && !stand) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                if (level) Level(filter.sharedMesh, filter.transform.localToWorldMatrix);
                else Stand(filter.sharedMesh, filter.transform.localToWorldMatrix);
            }
        }

        /// <summary>
        /// Where a piece meets what it stands on. Its underside is not flat (the cabinets' bottoms are rounded and
        /// warped by up to 6 cm), so standing it on its single lowest point left most of the foot in the air. The foot
        /// is cut into a 4 x 4 grid; each part that reaches down gives its lowest height, and the piece stands at the
        /// height three quarters of those parts reach: the few lower lumps go a centimetre or two into the floor,
        /// where they are not seen, and no edge hangs above it.
        /// </summary>
        static float FootLevel(Vector3[] world)
        {
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < world.Length; i++) { min = Vector3.Min(min, world[i]); max = Vector3.Max(max, world[i]); }
            const int N = 4;
            var lows = new float[N * N];
            for (int i = 0; i < lows.Length; i++) lows[i] = float.PositiveInfinity;
            float sx = Mathf.Max(1e-5f, max.x - min.x), sz = Mathf.Max(1e-5f, max.z - min.z);
            for (int i = 0; i < world.Length; i++)
            {
                int cx = Mathf.Min(N - 1, (int)((world[i].x - min.x) / sx * N)), cz = Mathf.Min(N - 1, (int)((world[i].z - min.z) / sz * N));
                int c = cx * N + cz;
                if (world[i].y < lows[c]) lows[c] = world[i].y;
            }
            var reach = new List<float>();
            foreach (float low in lows) if (low <= min.y + 0.12f) reach.Add(low);
            if (reach.Count == 0) return min.y;
            reach.Sort();
            return reach[Mathf.Min(reach.Count - 1, (reach.Count * 3) / 4)] + 0.004f;
        }

        // the cabinets: nothing turned, only stood at the level of their foot
        static void Stand(Mesh mesh, Matrix4x4 toWorld)
        {
            var local = mesh.vertices;
            var world = new Vector3[local.Length];
            for (int i = 0; i < local.Length; i++) world[i] = toWorld.MultiplyPoint3x4(local[i]);
            float foot = FootLevel(world);
            Matrix4x4 toLocal = toWorld.inverse;
            for (int i = 0; i < local.Length; i++) local[i] = toLocal.MultiplyPoint3x4(world[i] - new Vector3(0f, foot, 0f));
            mesh.vertices = local;
            mesh.RecalculateBounds();
            Debug.Log($"DuskPropLevelImport: {mesh.name} stands at its foot ({foot * 100f:F1} cm above its old pivot)");
        }

        static void Level(Mesh mesh, Matrix4x4 toWorld)
        {
            var local = mesh.vertices;
            var triangles = mesh.triangles;
            var world = new Vector3[local.Length];
            for (int i = 0; i < local.Length; i++) world[i] = toWorld.MultiplyPoint3x4(local[i]);

            // every face: its direction and its area
            int faces = triangles.Length / 3;
            var normal = new Vector3[faces];
            var area = new float[faces];
            for (int f = 0; f < faces; f++)
            {
                Vector3 a = world[triangles[f * 3]], b = world[triangles[f * 3 + 1]], c = world[triangles[f * 3 + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float twice = n.magnitude;
                area[f] = twice * 0.5f;
                normal[f] = twice > 1e-12f ? n / twice : Vector3.up;
            }

            // up: the direction, within 40 degrees of the present one, that the most surface is level to
            Vector3 up = Vector3.up;
            float best = Score(normal, area, up);
            for (float tilt = 2f; tilt <= 40f; tilt += 2f)
                for (float round = 0f; round < 360f; round += 6f)
                {
                    Vector3 u = Quaternion.AngleAxis(round, Vector3.up) * Quaternion.AngleAxis(tilt, Vector3.right) * Vector3.up;
                    float s = Score(normal, area, u);
                    if (s > best) { best = s; up = u; }
                }
            for (int pass = 0; pass < 2; pass++)            // then to the half degree
            {
                Vector3 centre = up;
                float span = pass == 0 ? 2f : 0.5f, step = span * 0.25f;
                for (float x = -span; x <= span; x += step)
                    for (float z = -span; z <= span; z += step)
                    {
                        Vector3 u = (Quaternion.Euler(x, 0f, z) * centre).normalized;
                        float s = Score(normal, area, u);
                        if (s > best) { best = s; up = u; }
                    }
            }

            // What it stands on decides: where the piece has an underside of its own (the faces looking down in its
            // lowest fifth), up is square to that, so the whole foot meets the table and no end of it sinks in.
            {
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                for (int i = 0; i < world.Length; i++) { float h = Vector3.Dot(world[i], up); low = Mathf.Min(low, h); high = Mathf.Max(high, h); }
                float fifth = low + (high - low) * 0.2f;
                Vector3 under = Vector3.zero; float underArea = 0f, allArea = 0f;
                for (int f = 0; f < faces; f++)
                {
                    allArea += area[f];
                    if (Vector3.Dot(normal[f], up) > -0.8f) continue;
                    Vector3 centre = (world[triangles[f * 3]] + world[triangles[f * 3 + 1]] + world[triangles[f * 3 + 2]]) / 3f;
                    if (Vector3.Dot(centre, up) > fifth) continue;
                    under += normal[f] * area[f]; underArea += area[f];
                }
                if (underArea > allArea * 0.02f && under.sqrMagnitude > 1e-10f)
                {
                    Vector3 stand = -under.normalized;
                    float off = Vector3.Angle(stand, up);
                    if (off > 1f && off < 25f)
                    {
                        Debug.Log($"DuskPropLevelImport: {mesh.name} stood on its underside ({off:F1} degrees from its level faces)");
                        up = stand;
                    }
                }
            }

            // sides: the turn about that up which squares the most upright surface to two horizontal axes
            Vector3 side = Vector3.ProjectOnPlane(Vector3.right, up).normalized;
            Vector3 bestSide = side;
            float bestTurn = -1f;
            for (float turn = 0f; turn < 90f; turn += 0.5f)
            {
                Vector3 a = Quaternion.AngleAxis(turn, up) * side, b = Vector3.Cross(up, a);
                float s = 0f;
                for (int f = 0; f < faces; f++)
                    if (Mathf.Abs(Vector3.Dot(normal[f], a)) > Cone || Mathf.Abs(Vector3.Dot(normal[f], b)) > Cone) s += area[f];
                if (s > bestTurn) { bestTurn = s; bestSide = a; }
            }

            // into that frame; the longer horizontal side along x
            Quaternion frame = Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(bestSide, up), up));
            for (int i = 0; i < world.Length; i++) world[i] = frame * world[i];

            // The reconstruction is true in the plane of its photograph and slides sideways with depth: seen from
            // above, the foot is a parallelogram. Find the turn and the slide that make the outline of the foot the
            // smallest upright rectangle, and slide the whole piece back by that. Heights are not touched.
            Vector3 slideX = Vector3.zero, slideZ = Vector3.zero;       // x += dot(slideX, p), z += dot(slideZ, p)
            {
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                for (int i = 0; i < world.Length; i++) { low = Mathf.Min(low, world[i].y); high = Mathf.Max(high, world[i].y); }
                float band = low + (high - low) * 0.12f;
                var footPoints = new List<Vector2>();
                for (int i = 0; i < world.Length; i++) if (world[i].y <= band) footPoints.Add(new Vector2(world[i].x, world[i].z));
                int stride = Mathf.Max(1, footPoints.Count / 500);
                float Outline(float yaw, float k, out float xs, out float zs)
                {
                    float c = Mathf.Cos(yaw * Mathf.Deg2Rad), s = Mathf.Sin(yaw * Mathf.Deg2Rad);
                    float x0 = float.PositiveInfinity, x1 = float.NegativeInfinity, z0 = x0, z1 = x1;
                    for (int i = 0; i < footPoints.Count; i += stride)
                    {
                        // the same turn Quaternion.Euler(0, yaw, 0) makes
                        float x = c * footPoints[i].x + s * footPoints[i].y, z = -s * footPoints[i].x + c * footPoints[i].y;
                        x += k * z;
                        if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z;
                    }
                    xs = x1 - x0; zs = z1 - z0;
                    return xs * zs;
                }
                float plain = float.PositiveInfinity, bestArea = float.PositiveInfinity, bestYaw = 0f, bestK = 0f;
                for (float yaw = 0f; yaw < 180f; yaw += 1f)
                {
                    plain = Mathf.Min(plain, Outline(yaw, 0f, out _, out _));
                    for (float k = -1.2f; k <= 1.2f; k += 0.02f)
                    {
                        float a = Outline(yaw, k, out _, out _);
                        if (a < bestArea) { bestArea = a; bestYaw = yaw; bestK = k; }
                    }
                }
                if (footPoints.Count > 30 && bestArea < plain * 0.9f && Mathf.Abs(bestK) > 0.06f)
                {
                    Quaternion turn = Quaternion.Euler(0f, bestYaw, 0f);
                    frame = turn * frame;
                    slideX = new Vector3(0f, 0f, bestK);
                    for (int i = 0; i < world.Length; i++)
                    {
                        Vector3 p = turn * world[i];
                        world[i] = new Vector3(p.x + bestK * p.z, p.y, p.z);
                    }
                    Debug.Log($"DuskPropLevelImport: {mesh.name} foot squared (turn {bestYaw:F0}, slide {bestK:F2}, outline {plain:F3} -> {bestArea:F3} m2)");
                }
            }
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (int i = 0; i < world.Length; i++) { min = Vector3.Min(min, world[i]); max = Vector3.Max(max, world[i]); }
            Quaternion quarter = max.z - min.z > max.x - min.x ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
            if (quarter != Quaternion.identity)
            {
                min = Vector3.positiveInfinity; max = Vector3.negativeInfinity;
                for (int i = 0; i < world.Length; i++)
                {
                    world[i] = quarter * world[i];
                    min = Vector3.Min(min, world[i]);
                    max = Vector3.Max(max, world[i]);
                }
            }

            // the foot: where the lowest two per cent of the surface points lie, so one stray low vertex does not lift the rest
            float foot = FootLevel(world);
            Vector3 shift = new Vector3(-(min.x + max.x) * 0.5f, -foot, -(min.z + max.z) * 0.5f);

            Matrix4x4 toLocal = toWorld.inverse;
            for (int i = 0; i < local.Length; i++) local[i] = toLocal.MultiplyPoint3x4(world[i] + shift);
            mesh.vertices = local;

            // directions follow the same turn, expressed in the mesh's own space
            Quaternion into = toWorld.rotation, back = Quaternion.Inverse(toWorld.rotation);
            var normals = mesh.normals;
            if (normals != null && normals.Length == local.Length)
            {
                for (int i = 0; i < normals.Length; i++)
                {
                    Vector3 n = frame * (into * normals[i]);
                    // a slide moves surface directions by its inverse transpose
                    n = new Vector3(n.x - slideZ.x * n.z, n.y, n.z - slideX.z * n.x).normalized;
                    normals[i] = back * (quarter * n);
                }
                mesh.normals = normals;
            }
            var tangents = mesh.tangents;
            if (tangents != null && tangents.Length == local.Length)
            {
                for (int i = 0; i < tangents.Length; i++)
                {
                    Vector3 t = frame * (into * new Vector3(tangents[i].x, tangents[i].y, tangents[i].z));
                    t = new Vector3(t.x + Vector3.Dot(slideX, t), t.y, t.z + Vector3.Dot(slideZ, t)).normalized;
                    t = back * (quarter * t);
                    tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
                }
                mesh.tangents = tangents;
            }
            mesh.RecalculateBounds();
        }

        // surface that is level to `up`: its top faces and its underside
        static float Score(Vector3[] normal, float[] area, Vector3 up)
        {
            float s = 0f;
            for (int f = 0; f < normal.Length; f++)
                if (Mathf.Abs(Vector3.Dot(normal[f], up)) > Cone) s += area[f];
            return s;
        }
    }
}
