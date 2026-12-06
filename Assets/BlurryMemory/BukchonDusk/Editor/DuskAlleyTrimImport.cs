using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlurryMemory.EditorTools
{
    /// <summary>
    /// The compound wall between hanok 3 and the tailor's was drawn to the middle of the tailor's end wall, so the end
    /// of its tiled coping came through that wall and hung in the room in front of the window. On import, the part of
    /// the boundary walls that lies inside a room is pressed back into the thickness of that room's wall. Nothing
    /// outside the rooms moves. (ArtSource/BukchonDusk/build_alley.py has the same wall; shorten it there when the
    /// alley is next rebuilt in Blender and this finds nothing to do.)
    /// </summary>
    public sealed class DuskAlleyTrimImport : AssetPostprocessor
    {
        const float IntoWall = 0.04f;       // how far past the room's inner face the pressed part ends

        public override uint GetVersion() => 1;

        void OnPostprocessModel(GameObject root)
        {
            if (Path.GetFileNameWithoutExtension(assetPath) != "BukchonDuskAlley") return;
            MeshFilter walls = null;
            var doors = new Dictionary<int, Vector3>();
            var insides = new Dictionary<int, Vector3>();
            var shelves = new List<(int house, Vector3 at)>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n == "BoundaryWalls") walls = t.GetComponent<MeshFilter>();
                else if (n.StartsWith("HouseDoor_") && int.TryParse(n.Substring(10), out int d)) doors[d] = t.position;
                else if (n.StartsWith("HouseInside_") && int.TryParse(n.Substring(12), out int i)) insides[i] = t.position;
                else if (n.StartsWith("PickupShelf_") && n.Length >= 14 && int.TryParse(n.Substring(12, 2), out int s)) shelves.Add((s, t.position));
            }
            if (walls == null || walls.sharedMesh == null) return;

            var mesh = walls.sharedMesh;
            var toWorld = walls.transform.localToWorldMatrix;
            var toLocal = toWorld.inverse;
            var v = mesh.vertices;
            int moved = 0;
            foreach (var pair in doors)
            {
                if (!insides.TryGetValue(pair.Key, out var inside)) continue;
                Vector3 forward = inside - pair.Value; forward.y = 0f;
                if (forward.sqrMagnitude < 0.01f) continue;
                forward.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, forward);
                // the room as the game measures it (DuskLiarGame.FindHouses): the shelves stand 0.75 m off the walls
                float sideMin = float.MaxValue, sideMax = float.MinValue, depthMax = 0f; int count = 0;
                foreach (var shelf in shelves)
                {
                    if (shelf.house != pair.Key) continue;
                    Vector3 r = shelf.at - pair.Value;
                    sideMin = Mathf.Min(sideMin, Vector3.Dot(r, side)); sideMax = Mathf.Max(sideMax, Vector3.Dot(r, side));
                    depthMax = Mathf.Max(depthMax, Vector3.Dot(r, forward)); count++;
                }
                if (count == 0) continue;
                sideMin -= 0.75f + IntoWall; sideMax += 0.75f + IntoWall; depthMax += 0.75f + IntoWall;
                float depthMin = -IntoWall, floor = pair.Value.y;
                for (int k = 0; k < v.Length; k++)
                {
                    Vector3 w = toWorld.MultiplyPoint3x4(v[k]);
                    if (w.y < floor - 0.6f || w.y > floor + 3.2f) continue;
                    Vector3 r = w - pair.Value;
                    float depth = Vector3.Dot(r, forward), across = Vector3.Dot(r, side);
                    if (depth <= depthMin || depth >= depthMax || across <= sideMin || across >= sideMax) continue;
                    // out by the nearest wall
                    float toLeft = across - sideMin, toRight = sideMax - across, toBack = depthMax - depth, toFront = depth - depthMin;
                    float least = Mathf.Min(Mathf.Min(toLeft, toRight), Mathf.Min(toBack, toFront));
                    if (least == toLeft) across = sideMin;
                    else if (least == toRight) across = sideMax;
                    else if (least == toBack) depth = depthMax;
                    else depth = depthMin;
                    w = pair.Value + forward * depth + side * across + Vector3.up * r.y;
                    v[k] = toLocal.MultiplyPoint3x4(w);
                    moved++;
                }
            }
            if (moved == 0) return;
            mesh.vertices = v;
            mesh.RecalculateBounds();
            Debug.Log($"DuskAlleyTrimImport: pressed {moved} boundary-wall vertices out of the rooms");
        }
    }
}
