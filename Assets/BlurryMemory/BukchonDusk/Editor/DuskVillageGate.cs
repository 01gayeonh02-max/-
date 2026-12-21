using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlurryMemory.EditorTools
{
    /// <summary>
    /// 마을(놀이마당)로 가는 대문채를 지나다닐 수 있게 한다. 골목 모형의 대문채는 문짝까지 한 덩어리로 닫혀 있고 충돌도 통짜 상자여서,
    /// 마당에서 마을로 걸어갈 길이 없었다. 이 메뉴는 FBX 는 그대로 두고:
    ///   1) 대문채 모형에서 앞 문짝·속을 채운 상자·뒷벽을 뺀 사본을 Generated/Gatehouse_Open.asset 으로 만들어 씬에 건다.
    ///   2) COL_World 에서 대문채 상자만 뺀 사본을 Generated/COL_World_GateOpen.asset 으로 만들어 씬에 건다.
    ///   3) "VillageGate" 를 만든다: 양옆 벽·문 위·바닥 디딤 충돌체와, 다가가면 안으로 열리는 문짝 두 짝(DuskSwingDoor).
    /// 몇 번을 돌려도 결과가 같다(늘 FBX 의 원본에서 다시 만든다). 골목 FBX 를 다시 들여온 뒤에는 한 번 더 돌린다.
    /// </summary>
    public static class DuskVillageGate
    {
        const string Folder = "Assets/BlurryMemory/BukchonDusk/Generated";
        const string Fbx = "Assets/BlurryMemory/BukchonDusk/BukchonDuskAlley.fbx";
        // 대문채(월드 좌표, 미터): 문간은 x 로 뻗고 z 로 지나간다
        const float X0 = 1.985f, X1 = 4.275f, Front = -3.79f, Back = -2.36f, Sill = 0.40f, Top = 2.30f;

        [MenuItem("BlurryMemory/마을 대문 열기 (대문채를 지나다닐 수 있게)")]
        public static string Open()
        {
            var house = GameObject.Find("Gatehouse");
            var world = GameObject.Find("COL_World");
            if (house == null || world == null) return "Gatehouse / COL_World 를 씬에서 찾지 못했습니다.";
            Mesh houseSource = Source("Gatehouse"), worldSource = Source("COL_World");
            if (houseSource == null || worldSource == null) return "골목 FBX 에서 원본 모형을 찾지 못했습니다.";
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/BlurryMemory/BukchonDusk", "Generated");

            var log = new System.Text.StringBuilder();
            var houseTf = house.transform;
            // 1) 문짝, 속 상자, 뒷벽
            Mesh opened = Cut(houseSource, houseTf, b =>
            {
                Vector3 c = b.center, s = b.size;
                bool inSpan = c.x > 1.95f && c.x < 4.38f;
                bool frontLeaf = c.z < -3.7f && s.z <= 0.06f && c.y > 0.5f && c.y < 2.3f && s.y < 1.95f && inSpan;
                bool core = s.x > 2f && s.z > 1f && s.y > 2.5f && Mathf.Abs(c.x - 3.13f) < 0.2f && c.y < 2f;
                bool backWall = c.z > -2.45f && c.z < -2.2f && c.y > 1f && c.y < 2.4f && s.z <= 0.06f && inSpan;
                bool backPost = c.z > -2.5f && c.z < -2.2f && Mathf.Abs(c.x - 3.13f) < 0.06f && s.y > 2.5f;
                return frontLeaf || core || backWall || backPost;
            }, log, "Gatehouse");
            Save(opened, Folder + "/Gatehouse_Open.asset");
            Undo.RecordObject(house.GetComponent<MeshFilter>(), "Open village gate");
            house.GetComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/Gatehouse_Open.asset");

            // 2) 충돌: 대문채 상자 하나만
            Mesh walls = Cut(worldSource, world.transform, b =>
            {
                Vector3 c = b.center, s = b.size;
                return Mathf.Abs(c.x - 3.13f) < 0.3f && Mathf.Abs(c.z + 3.1f) < 0.3f && s.x > 2.3f && s.x < 3.2f && s.z > 1.3f && s.z < 2.2f;
            }, log, "COL_World");
            Save(walls, Folder + "/COL_World_GateOpen.asset");
            var wallMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/COL_World_GateOpen.asset");
            world.GetComponent<MeshFilter>().sharedMesh = wallMesh;
            world.GetComponent<MeshCollider>().sharedMesh = wallMesh;

            // 3) 대문
            var old = GameObject.Find("VillageGate");
            if (old != null) Object.DestroyImmediate(old);
            var gate = new GameObject("VillageGate");
            gate.transform.SetParent(houseTf.parent, false);
            var mats = house.GetComponent<Renderer>().sharedMaterials;
            Material timber = mats.FirstOrDefault(m => m != null && m.name == "Timber") ?? mats[0];
            Material dark = mats.FirstOrDefault(m => m != null && m.name == "TimberDark") ?? timber;
            Material iron = mats.FirstOrDefault(m => m != null && m.name == "Iron") ?? dark;

            float mid = (X0 + X1) * 0.5f, depth0 = -4.0f, depth1 = -2.25f, midZ = (depth0 + depth1) * 0.5f, deep = depth1 - depth0;
            Solid(gate, "Wall W", new Vector3(1.86f, 1.6f, midZ), new Vector3(0.25f, 3.2f, deep));
            Solid(gate, "Wall E", new Vector3(4.40f, 1.6f, midZ), new Vector3(0.25f, 3.2f, deep));
            Solid(gate, "Lintel", new Vector3(mid, 2.85f, midZ), new Vector3(2.8f, 0.9f, deep));
            // 문지방(0.40)은 한 번에 못 넘는다: 밖에 낮은 디딤 하나씩, 안은 문지방 높이 바닥
            Solid(gate, "Floor", new Vector3(mid, Sill * 0.5f, midZ), new Vector3(X1 - X0, Sill, deep));
            Solid(gate, "Step S", new Vector3(mid, 0.1f, depth0 - 0.3f), new Vector3(X1 - X0, 0.2f, 0.6f));
            Solid(gate, "Step N", new Vector3(mid, 0.1f, depth1 + 0.3f), new Vector3(X1 - X0, 0.2f, 0.6f));
            // 디딤돌과 안쪽 마루, 천장(속을 채웠던 상자를 뺀 자리)
            Block(gate, "Stone S", new Vector3(mid, 0.1f, depth0 - 0.3f), new Vector3(X1 - X0, 0.2f, 0.6f), mats.FirstOrDefault(m => m != null && m.name == "Granite") ?? dark);
            Block(gate, "Stone N", new Vector3(mid, 0.1f, depth1 + 0.3f), new Vector3(X1 - X0, 0.2f, 0.6f), mats.FirstOrDefault(m => m != null && m.name == "Granite") ?? dark);
            Block(gate, "Boards", new Vector3(mid, Sill - 0.02f, (Front + Back) * 0.5f), new Vector3(X1 - X0 + 0.3f, 0.04f, Back - Front + 0.1f), dark);
            Block(gate, "Ceiling", new Vector3(mid, 2.93f, (Front + Back) * 0.5f), new Vector3(2.6f, 0.04f, Back - Front + 0.2f), dark);

            var watch = new GameObject("Doorway").transform;
            watch.SetParent(gate.transform, false);
            watch.position = new Vector3(mid, 0f, (Front + Back) * 0.5f);
            float leaf = (X1 - X0) * 0.5f - 0.01f;
            Leaf(gate, "Leaf W", new Vector3(X0, Sill, Front), 0f, -98f, leaf, watch, timber, dark, iron);
            Leaf(gate, "Leaf E", new Vector3(X1, Sill, Front), 180f, 98f, leaf, watch, timber, dark, iron);

            EditorUtility.SetDirty(house);
            EditorUtility.SetDirty(world);
            EditorSceneManager.MarkSceneDirty(house.scene);
            EditorSceneManager.SaveScene(house.scene);
            AssetDatabase.SaveAssets();
            log.Append("VillageGate 를 만들고 씬을 저장했습니다.");
            return log.ToString();
        }

        static Mesh Source(string name) => AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<Mesh>().FirstOrDefault(m => m.name == name);

        static void Save(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return; }
            // 같은 자산을 고쳐 쓴다: 씬이 가리키는 것이 끊기지 않는다
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = System.IO.Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(existing);
        }

        /// <summary>이어진 삼각형 묶음(부품)마다 월드 경계 상자를 재서, drop 이 참인 부품을 뺀 사본을 만든다.</summary>
        static Mesh Cut(Mesh source, Transform space, System.Func<Bounds, bool> drop, System.Text.StringBuilder log, string label)
        {
            var mesh = Object.Instantiate(source);
            mesh.name = source.name;
            var v = source.vertices;
            var key = new Dictionary<Vector3Int, int>();
            var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var k = Vector3Int.RoundToInt(v[i] * 1000f);
                if (!key.TryGetValue(k, out int n)) { n = key.Count; key[k] = n; }
                id[i] = n;
            }
            int removed = 0;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var tri = source.GetTriangles(s);
                var parent = Enumerable.Range(0, key.Count).ToArray();
                int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
                for (int t = 0; t < tri.Length; t += 3)
                {
                    int a = Find(id[tri[t]]);
                    parent[Find(id[tri[t + 1]])] = a;
                    parent[Find(id[tri[t + 2]])] = a;
                }
                var boxes = new Dictionary<int, Bounds>();
                for (int t = 0; t < tri.Length; t++)
                {
                    int root = Find(id[tri[t]]);
                    Vector3 p = space.TransformPoint(v[tri[t]]);
                    if (boxes.TryGetValue(root, out var b)) { b.Encapsulate(p); boxes[root] = b; } else boxes[root] = new Bounds(p, Vector3.zero);
                }
                var gone = new HashSet<int>(boxes.Where(kv => drop(kv.Value)).Select(kv => kv.Key));
                var kept = new List<int>(tri.Length);
                for (int t = 0; t < tri.Length; t += 3)
                {
                    if (gone.Contains(Find(id[tri[t]]))) continue;
                    kept.Add(tri[t]); kept.Add(tri[t + 1]); kept.Add(tri[t + 2]);
                }
                removed += gone.Count;
                mesh.SetTriangles(kept, s);
            }
            mesh.RecalculateBounds();
            log.Append(label).Append(": 부품 ").Append(removed).Append("개를 뺐습니다. ");
            return mesh;
        }

        static void Solid(GameObject gate, string name, Vector3 centre, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(gate.transform, false);
            go.transform.position = centre;
            go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
        }

        static GameObject Block(GameObject parent, string name, Vector3 centre, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = centre;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        // 경첩이 축, 문짝은 자기 +x 로 뻗는다(DuskSwingDoor 의 약속)
        static void Leaf(GameObject gate, string name, Vector3 hinge, float yaw, float openAngle, float width, Transform watch, Material timber, Material dark, Material iron)
        {
            var leaf = new GameObject(name);
            leaf.transform.SetParent(gate.transform, false);
            leaf.transform.SetPositionAndRotation(hinge, Quaternion.Euler(0f, yaw, 0f));
            float tall = Top - Sill;
            const int planks = 5;
            for (int i = 0; i < planks; i++)      // 널 다섯 장
                Block(leaf, "Plank " + i, new Vector3(width * (i + 0.5f) / planks, tall * 0.5f, 0f), new Vector3(width / planks - 0.012f, tall, 0.05f), timber);
            foreach (float y in new[] { 0.42f, 1.48f })      // 띠장은 양면에
                Block(leaf, "Rail", new Vector3(width * 0.5f, y, 0f), new Vector3(width - 0.03f, 0.11f, 0.09f), dark);
            Block(leaf, "Handle", new Vector3(width - 0.09f, tall * 0.5f, 0f), new Vector3(0.05f, 0.14f, 0.13f), iron);
            var door = leaf.AddComponent<DuskSwingDoor>();
            door.openAngle = openAngle;
            door.width = width;
            door.reach = 3.2f;
            door.seconds = 0.5f;
            door.watch = watch;
            door.height = tall;
        }
    }
}
